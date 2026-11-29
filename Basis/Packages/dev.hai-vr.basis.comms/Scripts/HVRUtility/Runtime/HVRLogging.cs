using System.Runtime.CompilerServices;
using UnityEngine;

namespace HVR.Basis.Comms.HVRUtility
{
    public static class HVRLogging
    {
        /// Logged once per call site: these report what other users send, so they can happen on every packet.
        [HideInCallstack] public static void ProtocolError(string message, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
            => BasisDebug.LogErrorOnce(message, BasisDebug.LogTag.Avatar, file, line);
        [HideInCallstack] public static void ProtocolWarning(string message) => BasisDebug.LogWarning(message, BasisDebug.LogTag.Avatar);
        [HideInCallstack] public static void ProtocolAssetMismatch(string message) => BasisDebug.LogError(message, BasisDebug.LogTag.Avatar);
        [HideInCallstack] public static void ProtocolDebug(string message) => BasisDebug.Log(message, BasisDebug.LogTag.Avatar);

        // Added by Vixxy
        [HideInCallstack] public static void ProtocolAccident(string message) => BasisDebug.LogError(message, BasisDebug.LogTag.Avatar);
        [HideInCallstack] public static void StateError(string message) => BasisDebug.LogError(message, BasisDebug.LogTag.Avatar);

        [HideInCallstack] public static void Debug(string message) => BasisDebug.Log(message, BasisDebug.LogTag.Avatar);
        [HideInCallstack] public static void LimitReached(string message) => BasisDebug.LogError(message, BasisDebug.LogTag.Avatar);
    }
}
