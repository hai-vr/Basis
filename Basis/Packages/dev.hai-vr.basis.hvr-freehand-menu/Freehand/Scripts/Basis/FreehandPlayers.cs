using System.Collections.Generic;
using Basis.Scripts.BasisSdk;
using Basis.Scripts.BasisSdk.Players;
using UnityEngine;

namespace HVR.Freehand.Internal
{
    // Direct call into Basis (replaces BasisPlayersShim.Local and GetAvatarScale).
    internal static class FreehandPlayers
    {
        public static BasisLocalPlayer Local => BasisLocalPlayer.Instance;

        /// <summary>Humanoid scale of the worn avatar, 1 at default height; 0 when no avatar is loaded.</summary>
        public static float GetAvatarScale(BasisPlayer player)
        {
            BasisAvatar avatar = player != null ? player.BasisAvatar : null;
            return avatar != null && avatar.IsReady ? avatar.HumanScale : 0f;
        }

        // Tests only: a stand-in for the local player's avatar (its bones are plain transforms).
        internal sealed class FakeRig
        {
            public Animator Animator;   // only its identity is used: a new one means a new avatar
            public float Scale = 1f;
            public readonly Dictionary<HumanBodyBones, Transform> Bones = new Dictionary<HumanBodyBones, Transform>();
        }

        internal static FakeRig Fake;

        /// <summary>The animator of the local player's avatar (null when there is none) and the avatar's scale (0 when unknown).</summary>
        public static Animator LocalAnimator(out float scale)
        {
            if (Fake != null)
            {
                scale = Fake.Scale;
                return Fake.Animator;
            }
            scale = 0f;
            BasisLocalPlayer p = Local;
            if (p == null) return null;
            BasisAvatar av = p.BasisAvatar;
            if (av == null) return null;
            Animator an = av.Animator;
            if (an == null) return null;
            scale = GetAvatarScale(p);
            return an;
        }

        /// <summary>A humanoid bone of the local avatar (null when it has none).</summary>
        public static Transform Bone(Animator animator, HumanBodyBones bone)
        {
            if (Fake != null) return Fake.Bones.TryGetValue(bone, out Transform t) ? t : null;
            return animator != null ? animator.GetBoneTransform(bone) : null;
        }
    }
}
