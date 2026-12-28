using GorillaLocomotion;
using UnityEngine;
using BepInEx;

namespace ABM
{
    static class BodyTracker
    {
        public static bool Active, CalibrateRequested;
        static bool calibrated, takenOver, searched, restored;
        static float readyAt;
        static Arm left, right;
        static GorillaIK ik;
        static Transform headBone;
        static Quaternion headOffset;
        static float anchor, neutralLine, neutralMid;
        static Vector3 neutralLeft, neutralRight, angles;

        public static Vector3 Neck()
        {
            Transform head = GorillaTagger.Instance.headCollider.transform;
            return head.position - head.rotation * new Vector3(0f, 0.07f, 0.09f);
        }

        public static void Tick(VRRig rig)
        {
            GorillaTagger tagger = GorillaTagger.Instance;
            if (tagger == null || GTPlayer.Instance == null) return;

            CalibrationScreen.Create(rig);
            ComputerMenu.Create();
            ElbowSync.Announce();
            if (UnityInput.Current.GetKeyDown(KeyCode.F3)) Settings.Enabled.Value = !Settings.Enabled.Value;
            if (UnityInput.Current.GetKeyDown(KeyCode.Alpha7) || UnityInput.Current.GetKeyDown(KeyCode.Keypad7))
            {
                Settings.GlassesFix.Value = !Settings.GlassesFix.Value;
            }

            if (!Settings.Enabled.Value) { CalibrateRequested = false; Release(); return; }
            if (CalibrationScreen.IsOpen)
            {
                if (!searched) Search(rig, tagger);
                Release();
                return;
            }

            Transform space = GTPlayer.Instance.turnParent.transform;
            Quaternion toSpace = Quaternion.Inverse(space.rotation);
            Vector3 neck = Neck();
            float headYaw = (toSpace * tagger.headCollider.transform.rotation).eulerAngles.y;
            Vector3 l = toSpace * (tagger.leftHandTransform.position - neck);
            Vector3 r = toSpace * (tagger.rightHandTransform.position - neck);
            Vector3 line = r - l;
            float lineYaw = Mathf.Atan2(line.x, line.z) * Mathf.Rad2Deg;
            Vector3 mid = (l + r) * 0.5f;
            float midYaw = Mathf.Atan2(mid.x, mid.z) * Mathf.Rad2Deg;

            if (CalibrateRequested)
            {
                CalibrateRequested = false;
                anchor = headYaw;
                Quaternion zero = Quaternion.Euler(0f, -anchor, 0f);
                neutralLeft = Relaxed(zero * l);
                neutralRight = Relaxed(zero * r);
                neutralLine = Mathf.DeltaAngle(headYaw, lineYaw);
                neutralMid = Mathf.DeltaAngle(headYaw, midYaw);
                if (!searched) Search(rig, tagger);
                if (left != null) { left.Calibrate(); right.Calibrate(); }
                calibrated = true;
                restored = true;
                Save();
            }
            if (!calibrated && !restored)
            {
                if (readyAt == 0f) readyAt = Time.time + 5f;
                else if (Time.time >= readyAt && line.magnitude > 0.1f) Restore(rig, tagger, headYaw);
            }
            if (!calibrated) return;

            float k = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(0.001f, Settings.Smooth.Value));
            Quaternion toBody = Quaternion.Euler(0f, -anchor, 0f);
            float lineWeight = Mathf.Clamp01((Flat(line) - 0.15f) / 0.25f);
            if ((toBody * line).x < -0.05f) lineWeight = 0f;
            float midWeight = 0.6f * Mathf.Clamp01((Flat(mid) - 0.15f) / 0.2f);
            if ((toBody * mid).z <= 0f) midWeight = 0f;
            Vector3 sum = Quaternion.Euler(0f, lineYaw - neutralLine, 0f) * Vector3.forward * lineWeight
                + Quaternion.Euler(0f, midYaw - neutralMid, 0f) * Vector3.forward * midWeight;
            if (sum.magnitude > 0.2f)
            {
                anchor = Mathf.LerpAngle(anchor, Mathf.Atan2(sum.x, sum.z) * Mathf.Rad2Deg, k);
            }
            else
            {
                float turned = Mathf.DeltaAngle(anchor, headYaw);
                float limit = Settings.NeckLimit.Value;
                if (Mathf.Abs(turned) > limit) anchor += turned - Mathf.Sign(turned) * limit;
            }

            Quaternion inv = Quaternion.Euler(0f, -anchor, 0f);
            Vector3 dl = Vector3.ClampMagnitude(inv * l - neutralLeft, 0.7f);
            Vector3 dr = Vector3.ClampMagnitude(inv * r - neutralRight, 0.7f);

            Vector3 wanted = new Vector3(
                Mathf.Clamp((dr.z + dl.z) * 15f - (dr.y + dl.y) * 20f, -15f, 30f),
                0f,
                Mathf.Clamp((dr.y - dl.y) * 35f + (dr.x + dl.x) * 15f, -25f, 25f));
            angles = Vector3.Lerp(angles, wanted * Settings.Strength.Value, k);

            Quaternion body = space.rotation * Quaternion.Euler(0f, anchor, 0f)
                * Quaternion.Euler(angles.x, 0f, angles.z);
            SetBody(rig, body, neck);
            Active = true;

            if (!Settings.GlassesFix.Value)
            {
                HeadAnchors.Restore();
                if (headBone != null) headBone.rotation = rig.head.rigTarget.rotation * headOffset;
            }

            if (left != null)
            {
                if (!takenOver) { ik.enabled = false; takenOver = true; }
                Quaternion anchorWorld = space.rotation * Quaternion.Euler(0f, anchor, 0f);
                left.Solve(body, anchorWorld * dl, -1f);
                right.Solve(body, anchorWorld * dr, 1f);
                ElbowSync.Send(left, right);
            }
        }

        public static void SetBody(VRRig rig, Quaternion rotation, Vector3 pivot)
        {
            Transform root = rig.transform;
            Transform h = rig.head.rigTarget, l = rig.leftHand.rigTarget, r = rig.rightHand.rigTarget;
            Vector3 hp = h.position, lp = l.position, rp = r.position;
            Quaternion hr = h.rotation, lr = l.rotation, rr = r.rotation;

            Quaternion delta = rotation * Quaternion.Inverse(root.rotation);
            root.position = pivot + delta * (root.position - pivot);
            root.rotation = rotation;

            if (Settings.GlassesFix.Value) HeadAnchors.Follow(GorillaTagger.Instance.headCollider.transform);

            h.position = hp; h.rotation = hr;
            l.position = lp; l.rotation = lr;
            r.position = rp; r.rotation = rr;
        }

        static void Search(VRRig rig, GorillaTagger tagger)
        {
            searched = true;
            ik = rig.GetComponent<GorillaIK>();
            headBone = ik != null ? ik.headBone : null;
            if (headBone == null) headBone = rig.transform.Find("rig/head");
            if (headBone == null) headBone = rig.transform.Find("rig/body/head");
            if (headBone != null)
                headOffset = Quaternion.Inverse(rig.head.rigTarget.rotation) * headBone.rotation;
            HeadAnchors.Capture(rig, headBone, tagger.headCollider.transform);

            if (ik != null)
            {
                left = Arm.Find(ik, rig.transform, "L", rig.leftHand.rigTarget, tagger.leftHandTransform);
                right = Arm.Find(ik, rig.transform, "R", rig.rightHand.rigTarget, tagger.rightHandTransform);
            }
            if (left == null || right == null)
            {
                left = right = null;
                Debug.LogWarning("[ABM] arm bones not found");
            }
        }

        static Vector3 Relaxed(Vector3 stretched)
        {
            return new Vector3(stretched.x, stretched.y - 0.2f, stretched.z * 0.55f);
        }

        static float Flat(Vector3 v)
        {
            return Mathf.Sqrt(v.x * v.x + v.z * v.z);
        }

        public static void ResetCalibration()
        {
            calibrated = false;
            restored = true;
            CalibrationStore.Clear();
            Release();
        }

        static void Save()
        {
            Vector3 upLeft = left != null ? left.Up : Vector3.up;
            Vector3 upRight = right != null ? right.Up : Vector3.up;
            float[] values =
            {
                neutralLeft.x, neutralLeft.y, neutralLeft.z,
                neutralRight.x, neutralRight.y, neutralRight.z,
                neutralLine, neutralMid,
                upLeft.x, upLeft.y, upLeft.z,
                upRight.x, upRight.y, upRight.z
            };
            CalibrationStore.Save(values);
        }

        static void Restore(VRRig rig, GorillaTagger tagger, float headYaw)
        {
            restored = true;
            float[] v;
            if (!CalibrationStore.TryLoad(out v)) return;

            if (!searched) Search(rig, tagger);
            neutralLeft = new Vector3(v[0], v[1], v[2]);
            neutralRight = new Vector3(v[3], v[4], v[5]);
            neutralLine = v[6];
            neutralMid = v[7];
            if (left != null) left.Up = new Vector3(v[8], v[9], v[10]);
            if (right != null) right.Up = new Vector3(v[11], v[12], v[13]);
            anchor = headYaw;
            calibrated = true;
        }

        static void Release()
        {
            if (Active) HeadAnchors.Restore();
            Active = false;
            angles = Vector3.zero;
            if (left != null) left.Forget();
            if (right != null) right.Forget();
            if (!takenOver) return;
            left.Reset();
            right.Reset();
            ik.enabled = true;
            takenOver = false;
        }
    }
}
