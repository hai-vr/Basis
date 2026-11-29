using System;
using System.Collections.Generic;
using UnityEngine;

namespace HVR.Freehand.Internal
{
    // The MonoBehaviour on the Freehand menu prefab, kept as small as possible: it owns what Unity serializes (the references the builder assigns, below) and forwards Unity's
    // messages to the menu (FreehandMenuCore; see FreehandMenuCore.cs for the description of the menu and its areas). The script GUID of this file is the one the prefab refers to.
    // The menu is made by CoreFactory (normally the FreehandMenuCore compiled into the package, which registers itself); a development client can replace it while it runs (SwapCore, CoreFactory).
    internal sealed class FreehandMenu : MonoBehaviour
    {
        // ---- References assigned by the builder ----
        public Transform menuTextRoot;           // 3456 TextMeshPro children, see TextIndex: ((set * 2 + hand) * 3 + kind) * 64 + slot; 3456 = the desktop pointer
        public Transform menuLinesRoot;          // 20 two-bone capsules (see Cap*); each has the children bone A, bone B
        public AudioSource menuClickSource;
        public AudioClip menuClickClip;
        public Transform menuGhostRoot;          // 512 TextMeshPro children: the read-only copies of other players menus, (ghost * 64 + slot) * 2 + (0 label, 1 value); then one template per font set
        public Transform menuBackRoot;           // 6 owners (hand 0, hand 1, ghost 0-3) x 64 slots
        public Transform menuIconRoot;           // 2 * IconQuads squares (hand * IconQuads + n): a quad with FreehandMenuIcon.shader, each gets its own material at run time
        public Transform menuHueRoot;            // 2 objects: the colour picker of each hand (FreehandMenuHue.shader)
        public Transform menuDotsRoot;           // 2 children: the cursor of each hand, a quad with FreehandMenuDot.shader (also the desktop pointer)
        public Transform menuPlateRoot;          // 24 TextMeshPro children: 0-1 the plates of the hands, 2-5 the plates of the ghosts, 6-14 the knock materials of the font sets, 15-23 the same depth-tested
        public Transform menuDiscRoot;           // 6 children: the disc of a slider (0-1 per local hand, 2-5 per ghost), a flat white disc with a soft shadow in the XY plane
        public Shader menuGlowShader;            // FreehandMenuGlow.shader, the faint background (its material is made at run time)

        // The shells that exist (a development module gives each of them its menu).
        internal static readonly List<FreehandMenu> Live = new List<FreehandMenu>();

        // Makes the menu of a shell. The built-in menu registers itself (FreehandCoreRegistration, before the first scene loads); a development module can replace it while the client
        // runs. This file and the bootstrap do not refer to the menu's classes: everything behind IFreehandCore can come from another assembly.
        internal static Func<FreehandMenu, IFreehandCore> CoreFactory;

        private IFreehandCore _active;
        private bool _started, _enabled;

        // The menu now running, whichever assembly it comes from.
        internal IFreehandCore Active { get { return _active; } }

        // Stops the menu now running (as if the component were disabled and destroyed), then starts next (null: none) as if it had been there from the beginning.
        internal void SwapCore(IFreehandCore next)
        {
            IFreehandCore old = _active;
            _active = null;
            if (old != null)
            {
                if (_enabled) old.OnDisable();
                old.OnDestroy();
            }
            _active = next;
            if (next == null) return;
            next.Awake();
            if (_started) next.Start();
            if (_enabled) next.OnEnable();
        }

        private void Awake()
        {
            Live.Add(this);
            _active = CoreFactory != null ? CoreFactory(this) : null;
            if (_active != null) _active.Awake();
        }

        private void Start()
        {
            _started = true;
            if (_active != null) _active.Start();
        }

        private void OnEnable()
        {
            _enabled = true;
            if (_active != null) _active.OnEnable();
        }

        private void OnDisable()
        {
            _enabled = false;
            if (_active != null) _active.OnDisable();
        }

        private void OnDestroy()
        {
            Live.Remove(this);
            if (_active != null) _active.OnDestroy();
            _active = null;
        }
    }
}
