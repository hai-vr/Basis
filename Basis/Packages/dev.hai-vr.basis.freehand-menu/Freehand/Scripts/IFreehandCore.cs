namespace HVR.Freehand.Internal
{
    // What the shell (FreehandMenu, the MonoBehaviour on the prefab) needs from the menu: Unity's messages, forwarded, and the release of the player's controls.
    // FreehandMenuCore implements it. In a development client (package dev.hai-vr.basis.build-hotreload) a module DLL can supply another implementation
    // (FreehandMenu.CoreFactory / SwapCore); in every other client the core compiled into this assembly is the only one.
    internal interface IFreehandCore
    {
        void Awake();
        void Start();
        void OnEnable();
        void OnDisable();
        void OnDestroy();
        void ReleasePlayer();
    }
}
