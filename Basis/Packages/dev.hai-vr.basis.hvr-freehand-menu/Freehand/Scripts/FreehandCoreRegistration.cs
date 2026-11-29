using UnityEngine;

namespace HVR.Freehand.Internal
{
    // Tells the shell (FreehandMenu) which menu to make: the FreehandMenuCore of this assembly. Runs before the first scene loads, so it is in place when the prefab is instantiated.
    internal static class FreehandCoreRegistration
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void Register()
        {
            FreehandMenu.CoreFactory = shell => new FreehandMenuCore(shell);
        }
    }
}
