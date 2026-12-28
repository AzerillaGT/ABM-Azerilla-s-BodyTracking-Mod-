using System.Collections.Generic;
using UnityEngine;

namespace ABM
{
    static class HeadAnchors
    {
        static readonly List<Transform> bones = new List<Transform>();
        static Vector3[] offsets, restPositions;
        static Quaternion[] rotations, restRotations;

        public static void Capture(VRRig rig, Transform headBone, Transform hmd)
        {
            bones.Clear();
            Transform[] candidates =
            {
                headBone,
                rig.transform.Find("rig/head"),
                rig.transform.Find("rig/body/head"),
                rig.transform.Find("rig/body_pivot/head"),
                rig.transform.Find("rig/body_pivot/body/head")
            };
            foreach (Transform bone in candidates)
                if (bone != null && bone != rig.head.rigTarget && !bones.Contains(bone)) bones.Add(bone);

            offsets = new Vector3[bones.Count];
            restPositions = new Vector3[bones.Count];
            rotations = new Quaternion[bones.Count];
            restRotations = new Quaternion[bones.Count];
            for (int i = 0; i < bones.Count; i++)
            {
                offsets[i] = Quaternion.Inverse(hmd.rotation) * (bones[i].position - hmd.position);
                rotations[i] = Quaternion.Inverse(hmd.rotation) * bones[i].rotation;
                restPositions[i] = bones[i].localPosition;
                restRotations[i] = bones[i].localRotation;
            }
        }

        public static void Follow(Transform hmd)
        {
            for (int i = 0; i < bones.Count; i++)
            {
                bones[i].position = hmd.position + hmd.rotation * offsets[i];
                bones[i].rotation = hmd.rotation * rotations[i];
            }
        }

        public static void Restore()
        {
            for (int i = 0; i < bones.Count; i++)
            {
                bones[i].localPosition = restPositions[i];
                bones[i].localRotation = restRotations[i];
            }
        }
    }
}
