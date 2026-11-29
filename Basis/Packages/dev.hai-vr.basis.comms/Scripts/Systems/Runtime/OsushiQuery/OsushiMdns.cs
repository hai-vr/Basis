// Minimal multicast DNS (RFC 6762) and DNS service discovery (RFC 6763), IPv4 only.
// Only what OsushiQuery needs: advertise loopback services, answer queries, send queries, read answers.
// Not implemented: probing and conflict resolution, known-answer suppression, response delays and
// rate limiting, legacy unicast queries, service type enumeration, record caching, IPv6.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace HVR.Osushi
{
    internal sealed class OsushiMdns : IDisposable
    {
        private const int MdnsPort = 5353;
        private const ushort TypeA = 1;
        private const ushort TypePtr = 12;
        private const ushort TypeTxt = 16;
        private const ushort TypeSrv = 33;
        private const ushort TypeAny = 255;
        private const ushort ClassIn = 1;
        private const ushort CacheFlush = 0x8000;
        private const ushort ResponseFlags = 0x8400; // Response, authoritative
        private const uint HostTtl = 120;
        private const uint ServiceTtl = 4500;
        private const int SecondAnnouncementMs = 1000;
        private const int InterfaceRefreshMs = 5000;

        private readonly IPEndPoint _group = new IPEndPoint(IPAddress.Parse("224.0.0.251"), MdnsPort);
        private readonly List<Service> _services = new List<Service>();
        private readonly HashSet<IPAddress> _joined = new HashSet<IPAddress>();
        private readonly object _sendLock = new object();
        private readonly Action<string> _logWarning;
        private volatile IPAddress[] _addresses = Array.Empty<IPAddress>();
        private volatile bool _isStopping;
        private Socket _socket;
        private Thread _thread;

        /// Raised on the receive thread with: instance name, service type (such as "_osc._udp"), port.
        public event Action<string, string, ushort> InstanceDiscovered;

        public OsushiMdns(Action<string> logWarning)
        {
            _logWarning = logWarning;
        }

        /// Call before Start. The service is advertised as being on 127.0.0.1.
        public void Advertise(string instanceName, string serviceType, ushort port)
        {
            if (_thread != null) throw new InvalidOperationException("Advertise must be called before Start");

            var type = TypeName(serviceType);
            _services.Add(new Service
            {
                Type = type,
                Instance = new[] { instanceName }.Concat(type).ToArray(),
                Host = new[] { instanceName, "local" },
                Port = port
            });
        }

        public void Start()
        {
            if (_thread != null) return;

            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            try
            {
                // Other mDNS software on this computer is likely to be using the same port.
                socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                socket.Bind(new IPEndPoint(IPAddress.Any, MdnsPort));
                socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastLoopback, true);
                socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 255);
            }
            catch
            {
                socket.Dispose();
                throw;
            }

            _socket = socket;
            _isStopping = false;
            RefreshInterfaces();
            Announce(false);

            _thread = new Thread(ReceiveLoop) { IsBackground = true, Name = "OsushiMdns" };
            _thread.Start();
        }

        public void Query(string serviceType)
        {
            Multicast(BuildQuery(TypeName(serviceType)));
        }

        public void Dispose()
        {
            _isStopping = true;
            _thread?.Join(1000);
            _thread = null;

            if (_socket == null) return;

            Announce(true);
            lock (_sendLock)
            {
                _socket.Dispose();
                _socket = null;
            }
            _joined.Clear();
        }

        private void ReceiveLoop()
        {
            var buffer = new byte[9000];
            var clock = Stopwatch.StartNew();
            var announcedTwice = false;
            long nextRefresh = InterfaceRefreshMs;

            while (!_isStopping)
            {
                try
                {
                    if (!announcedTwice && clock.ElapsedMilliseconds >= SecondAnnouncementMs)
                    {
                        announcedTwice = true;
                        Announce(false);
                    }
                    if (clock.ElapsedMilliseconds >= nextRefresh)
                    {
                        nextRefresh = clock.ElapsedMilliseconds + InterfaceRefreshMs;
                        RefreshInterfaces();
                    }

                    if (!_socket.Poll(250_000, SelectMode.SelectRead)) continue;

                    EndPoint sender = new IPEndPoint(IPAddress.Any, 0);
                    var length = _socket.ReceiveFrom(buffer, ref sender);
                    Handle(buffer, length, (IPEndPoint)sender);
                }
                catch (InvalidDataException)
                {
                    // Anyone on the network can send us a malformed packet. Ignore it.
                }
                catch (Exception e)
                {
                    if (_isStopping) break;
                    _logWarning?.Invoke($"mDNS receive failed: {e.Message}");
                    Thread.Sleep(250);
                }
            }
        }

        private void Handle(byte[] data, int length, IPEndPoint sender)
        {
            if (sender.Port != MdnsPort) return;

            var message = Message.Parse(data, length);
            if (!message.IsResponse)
            {
                foreach (var service in _services)
                {
                    if (message.Questions.Any(service.IsAnsweredBy))
                    {
                        Multicast(BuildResponse(service, false));
                    }
                }
                return;
            }

            // Only trust answers from this computer: we connect to the discovered ports on 127.0.0.1.
            if (!_addresses.Contains(sender.Address)) return;

            foreach (var pointer in message.Records)
            {
                if (pointer.Type != TypePtr || pointer.Ttl == 0) continue;
                if (pointer.Name.Length != 3 || pointer.Target.Length != 4) continue;

                var server = message.Records.FirstOrDefault(r => r.Type == TypeSrv && r.Ttl != 0 && SameName(r.Name, pointer.Target));
                if (server == null || server.Port == 0) continue;

                InstanceDiscovered?.Invoke(pointer.Target[0], $"{pointer.Name[0]}.{pointer.Name[1]}", server.Port);
            }
        }

        private void RefreshInterfaces()
        {
            var addresses = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .Select(n => n.GetIPProperties().UnicastAddresses
                    .Select(u => u.Address)
                    .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork))
                .Where(a => a != null)
                .ToArray();

            _joined.IntersectWith(addresses);
            foreach (var address in addresses)
            {
                if (_joined.Contains(address)) continue;
                try
                {
                    _socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(_group.Address, address));
                    _joined.Add(address);
                }
                catch (SocketException e)
                {
                    _logWarning?.Invoke($"mDNS could not join the multicast group on {address}: {e.Message}");
                }
            }

            _addresses = addresses;
        }

        private void Announce(bool goodbye)
        {
            foreach (var service in _services)
            {
                Multicast(BuildResponse(service, goodbye));
            }
        }

        // Sends one copy of the packet out of every network interface.
        private void Multicast(byte[] packet)
        {
            lock (_sendLock)
            {
                if (_socket == null) return;

                foreach (var address in _addresses)
                {
                    try
                    {
                        _socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, address.GetAddressBytes());
                        _socket.SendTo(packet, _group);
                    }
                    catch (SocketException)
                    {
                        // The interface may have just gone away, or it may not allow multicast.
                    }
                }
            }
        }

        private static string[] TypeName(string serviceType) => $"{serviceType}.local".Split('.');

        private static bool SameName(string[] a, string[] b) => a.SequenceEqual(b, StringComparer.OrdinalIgnoreCase);

        private static byte[] BuildQuery(string[] name)
        {
            var packet = new MemoryStream();
            WriteHeader(packet, 0, 1, 0, 0);
            WriteName(packet, name);
            WriteUInt16(packet, TypePtr);
            WriteUInt16(packet, ClassIn);
            return packet.ToArray();
        }

        // A goodbye is the same packet with every TTL set to zero.
        private static byte[] BuildResponse(Service service, bool goodbye)
        {
            var hostTtl = goodbye ? 0 : HostTtl;
            var serviceTtl = goodbye ? 0 : ServiceTtl;

            var server = new MemoryStream();
            WriteUInt16(server, 0); // Priority
            WriteUInt16(server, 0); // Weight
            WriteUInt16(server, service.Port);
            WriteName(server, service.Host);

            var text = new MemoryStream();
            WriteString(text, "txtvers=1");

            var packet = new MemoryStream();
            WriteHeader(packet, ResponseFlags, 0, 1, 3);
            var pointer = new MemoryStream();
            WriteName(pointer, service.Instance);
            WriteRecord(packet, service.Type, TypePtr, ClassIn, serviceTtl, pointer.ToArray());
            WriteRecord(packet, service.Instance, TypeSrv, ClassIn | CacheFlush, hostTtl, server.ToArray());
            WriteRecord(packet, service.Instance, TypeTxt, ClassIn | CacheFlush, serviceTtl, text.ToArray());
            WriteRecord(packet, service.Host, TypeA, ClassIn | CacheFlush, hostTtl, IPAddress.Loopback.GetAddressBytes());
            return packet.ToArray();
        }

        private static void WriteHeader(Stream stream, ushort flags, ushort questions, ushort answers, ushort additionals)
        {
            WriteUInt16(stream, 0); // ID
            WriteUInt16(stream, flags);
            WriteUInt16(stream, questions);
            WriteUInt16(stream, answers);
            WriteUInt16(stream, 0); // Authorities
            WriteUInt16(stream, additionals);
        }

        private static void WriteRecord(Stream stream, string[] name, ushort type, ushort recordClass, uint ttl, byte[] data)
        {
            WriteName(stream, name);
            WriteUInt16(stream, type);
            WriteUInt16(stream, recordClass);
            WriteUInt16(stream, (ushort)(ttl >> 16));
            WriteUInt16(stream, (ushort)ttl);
            WriteUInt16(stream, (ushort)data.Length);
            stream.Write(data, 0, data.Length);
        }

        private static void WriteName(Stream stream, string[] labels)
        {
            foreach (var label in labels)
            {
                WriteString(stream, label);
            }
            stream.WriteByte(0);
        }

        private static void WriteString(Stream stream, string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            if (bytes.Length == 0 || bytes.Length > 63) throw new ArgumentException($"Invalid DNS label: '{value}'");
            stream.WriteByte((byte)bytes.Length);
            stream.Write(bytes, 0, bytes.Length);
        }

        private static void WriteUInt16(Stream stream, ushort value)
        {
            stream.WriteByte((byte)(value >> 8));
            stream.WriteByte((byte)value);
        }

        private sealed class Service
        {
            public string[] Type;     // _oscjson, _tcp, local
            public string[] Instance; // Name, _oscjson, _tcp, local
            public string[] Host;     // Name, local
            public ushort Port;

            public bool IsAnsweredBy(Question q) =>
                (q.Type == TypePtr || q.Type == TypeAny) && SameName(q.Name, Type)
                || (q.Type == TypeSrv || q.Type == TypeTxt || q.Type == TypeAny) && SameName(q.Name, Instance)
                || (q.Type == TypeA || q.Type == TypeAny) && SameName(q.Name, Host);
        }

        private sealed class Question
        {
            public string[] Name;
            public ushort Type;
        }

        private sealed class Record
        {
            public string[] Name;
            public ushort Type;
            public uint Ttl;
            public string[] Target; // PTR only
            public ushort Port;     // SRV only
        }

        private sealed class Message
        {
            public bool IsResponse;
            public readonly List<Question> Questions = new List<Question>();
            public readonly List<Record> Records = new List<Record>(); // Answers, authorities and additionals

            public static Message Parse(byte[] data, int length)
            {
                var reader = new Reader(data, length);
                reader.UInt16(); // ID
                var flags = reader.UInt16();
                var questionCount = reader.UInt16();
                var recordCount = reader.UInt16() + reader.UInt16() + reader.UInt16();

                var message = new Message { IsResponse = (flags & 0x8000) != 0 };
                if ((flags & 0x780F) != 0) throw new InvalidDataException(); // Opcode and response code must be zero

                for (var i = 0; i < questionCount; i++)
                {
                    var question = new Question { Name = reader.Name(), Type = reader.UInt16() };
                    reader.UInt16(); // Class
                    message.Questions.Add(question);
                }

                for (var i = 0; i < recordCount; i++)
                {
                    var record = new Record { Name = reader.Name(), Type = reader.UInt16() };
                    reader.UInt16(); // Class
                    record.Ttl = (uint)(reader.UInt16() << 16 | reader.UInt16());
                    var dataLength = reader.UInt16();
                    var end = reader.Position + dataLength;
                    if (end > length) throw new InvalidDataException();

                    if (record.Type == TypePtr)
                    {
                        record.Target = reader.Name();
                    }
                    else if (record.Type == TypeSrv)
                    {
                        reader.UInt16(); // Priority
                        reader.UInt16(); // Weight
                        record.Port = reader.UInt16();
                    }

                    reader.Position = end;
                    message.Records.Add(record);
                }

                return message;
            }
        }

        private sealed class Reader
        {
            private readonly byte[] _data;
            private readonly int _length;
            public int Position;

            public Reader(byte[] data, int length)
            {
                _data = data;
                _length = length;
            }

            private byte ByteAt(int index)
            {
                if (index >= _length) throw new InvalidDataException();
                return _data[index];
            }

            public ushort UInt16()
            {
                var value = (ushort)(ByteAt(Position) << 8 | ByteAt(Position + 1));
                Position += 2;
                return value;
            }

            // Reads a possibly compressed name (RFC 1035 section 4.1.4).
            public string[] Name()
            {
                var labels = new List<string>();
                var cursor = Position;
                var earliest = Position; // Pointers must keep going backwards, so they cannot loop.
                var resumeAt = -1;
                var size = 0;

                while (true)
                {
                    int count = ByteAt(cursor);
                    if (count == 0) break;

                    if ((count & 0xC0) == 0xC0)
                    {
                        var target = (count & 0x3F) << 8 | ByteAt(cursor + 1);
                        if (target >= earliest) throw new InvalidDataException();
                        if (resumeAt < 0) resumeAt = cursor + 2;
                        cursor = earliest = target;
                        continue;
                    }

                    size += count + 1;
                    if ((count & 0xC0) != 0 || size > 254 || cursor + 1 + count > _length) throw new InvalidDataException();
                    labels.Add(Encoding.UTF8.GetString(_data, cursor + 1, count));
                    cursor += count + 1;
                }

                Position = resumeAt >= 0 ? resumeAt : cursor + 1;
                return labels.ToArray();
            }
        }
    }
}
