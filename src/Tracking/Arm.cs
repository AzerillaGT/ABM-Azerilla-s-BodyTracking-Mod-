using UnityEngine;

namespace ABM
{
    class Arm
    {
        public Vector3 SentPole, SentReach;
        Transform root, shoulder, upper, fore, hand, target, controller;
        Quaternion restShoulder, restUpper, restFore, restHandRot, handRotation;
        Vector3 restHandPos, controllerUp;
        float foreLen;
        bool hasPole;
        Vector3 lastDir, lastPole;

        public static Arm Find(GorillaIK ik, Transform rig, string s, Transform target, Transform controller)
        {
            Arm a = new Arm();
            bool left = s == "L";
            Transform upper = left ? ik.leftUpperArm : ik.rightUpperArm;
            Transform fore = left ? ik.leftLowerArm : ik.rightLowerArm;
            Transform hand = left ? ik.leftHand : ik.rightHand;
            Transform shoulder = upper != null ? upper.parent : null;
            if (shoulder == null) shoulder = rig.Find("rig/body_pivot/body/shoulder." + s);
            if (shoulder == null) shoulder = rig.Find("rig/body/shoulder." + s);
            if (upper == null && shoulder != null) upper = shoulder.Find("upper_arm." + s);
            if (fore == null && upper != null) fore = upper.Find("forearm." + s);
            if (hand == null && fore != null) hand = fore.Find("hand." + s);
            if (hand == null) hand = rig.Find("rig/hand." + s);
            if (shoulder == null || upper == null || fore == null || hand == null) return null;

            a.root = rig;
            a.shoulder = shoulder;
            a.upper = upper;
            a.fore = fore;
            a.hand = hand;
            a.target = target;
            a.controller = controller;
            a.restShoulder = shoulder.localRotation;
            a.restUpper = upper.localRotation;
            a.restFore = fore.localRotation;
            a.restHandPos = hand.localPosition;
            a.restHandRot = hand.localRotation;
            a.handRotation = Quaternion.Inverse(target.rotation) * hand.rotation;
            a.foreLen = Vector3.Distance(fore.position, hand.position) / Mathf.Max(1e-4f, rig.lossyScale.x);
            if (a.foreLen < 0.05f || a.foreLen > 2f) a.foreLen = 0.3816895f;
            return a;
        }

        public Vector3 Up
        {
            get { return controllerUp; }
            set { controllerUp = value; Forget(); }
        }

        public void Calibrate()
        {
            controllerUp = Quaternion.Inverse(controller.rotation) * Vector3.up;
            Forget();
        }

        public void Forget() { hasPole = false; }

        public void Reset()
        {
            shoulder.localRotation = restShoulder;
            upper.localRotation = restUpper;
            fore.localRotation = restFore;
            hand.localPosition = restHandPos;
            hand.localRotation = restHandRot;
        }

        const float PoleLo = 0.15f, PoleHi = 0.45f, PoleSlow = 1.5f, PoleFast = 12f;

        public void Solve(Quaternion body, Vector3 reach, float side)
        {
            Vector3 dir = Prepare(body, reach);
            Quaternion inv = Quaternion.Inverse(body);

            float outw = dir.x * side;
            float up = Mathf.Max(0f, dir.y);
            float down = Mathf.Max(0f, -dir.y);
            float back = Mathf.Max(0f, -dir.z);
            float roll = (inv * (controller.rotation * controllerUp)).x * side;
            float hx = 0.55f + 1.5f * up + 2f * Mathf.Max(0f, outw) * down + 1.2f * down * back - 0.6f * roll;
            float hy = -1f + 1.2f * up;
            float blend = Smooth(0.05f, 0.45f, Mathf.Max(0f, -outw));
            Vector3 hint = new Vector3(side * Mathf.Lerp(hx, 0.9f, blend), hy, -0.6f + blend).normalized;

            Vector3 flat = Vector3.ProjectOnPlane(hint, dir);
            float m = flat.magnitude;
            Vector3 want = m > 1e-5f ? flat / m : Vector3.zero;
            float conf = Smooth(PoleLo, PoleHi, m);

            Vector3 pole;
            if (!hasPole)
            {
                pole = m > 0.1f ? want : Fallback(dir, side);
            }
            else
            {
                Vector3 carry = Vector3.ProjectOnPlane(lastPole, dir);
                if (carry.sqrMagnitude < 0.04f)
                    carry = Vector3.ProjectOnPlane(Quaternion.FromToRotation(lastDir, dir) * lastPole, dir);
                if (carry.sqrMagnitude < 1e-6f) carry = m > 0.1f ? want : Fallback(dir, side);
                carry.Normalize();
                Vector3 targetPole = conf > 0f ? want : carry;
                float speed = Mathf.Lerp(PoleSlow, PoleFast, conf);
                pole = RotateDir(carry, targetPole, dir, speed * Mathf.Min(Time.deltaTime, 0.1f));
                pole = Vector3.ProjectOnPlane(pole, dir);
                if (pole.sqrMagnitude < 1e-6f) pole = carry;
                pole.Normalize();
            }
            hasPole = true;
            lastDir = dir;
            lastPole = pole;
            SentPole = pole;
            SentReach = inv * reach;
            Place(body, dir, pole);
        }

        public void Follow(Quaternion body, Vector3 reach, Vector3 pole, float side)
        {
            Vector3 dir = Prepare(body, body * reach);
            Vector3 flat = Vector3.ProjectOnPlane(pole, dir);
            Place(body, dir, flat.sqrMagnitude > 1e-4f ? flat.normalized : Fallback(dir, side));
        }

        Vector3 Prepare(Quaternion body, Vector3 reach)
        {
            Reset();
            Vector3 joint = upper.position - shoulder.position;
            Quaternion shrug = Quaternion.FromToRotation(joint, joint + reach * Settings.ShoulderReach.Value);
            shoulder.rotation = Quaternion.RotateTowards(Quaternion.identity, shrug, 30f) * shoulder.rotation;
            Vector3 local = Quaternion.Inverse(body) * (target.position - upper.position);
            return local.sqrMagnitude > 1e-8f ? local.normalized : (hasPole ? lastDir : Vector3.down);
        }

        void Place(Quaternion body, Vector3 dir, Vector3 pole)
        {
            Vector3 s = upper.position;
            float a = Vector3.Distance(s, fore.position);
            float b = foreLen * Mathf.Max(1e-4f, root.lossyScale.x);
            float d = Mathf.Clamp((target.position - s).magnitude, Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);

            float cos = Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f);
            Vector3 dirW = body * dir;
            Vector3 hinge = body * Vector3.Cross(dir, pole);
            Vector3 elbow = s + dirW * (a * cos) + (body * pole) * (a * Mathf.Sqrt(1f - cos * cos));
            upper.rotation = Aim(fore.position - s, elbow - s, hinge) * upper.rotation;
            Vector3 wrist = s + dirW * d;
            fore.rotation = Aim(fore.rotation * Vector3.up, wrist - fore.position, hinge) * fore.rotation;
            hand.position = wrist;
            hand.rotation = target.rotation * handRotation;
        }

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        static Vector3 Fallback(Vector3 dir, float side)
        {
            Vector3 p = Vector3.ProjectOnPlane(new Vector3(side * 0.8f, 0.35f, 0.8f), dir);
            if (p.sqrMagnitude < 0.04f) p = Vector3.ProjectOnPlane(Vector3.down, dir);
            if (p.sqrMagnitude < 0.04f) p = Vector3.ProjectOnPlane(new Vector3(side, 0f, 0f), dir);
            if (p.sqrMagnitude < 1e-6f) p = Vector3.Cross(dir, Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.right);
            return p.normalized;
        }

        static Vector3 RotateDir(Vector3 from, Vector3 to, Vector3 normal, float maxRadians)
        {
            if (maxRadians <= 0f) return from;
            float angle = Vector3.Angle(from, to) * Mathf.Deg2Rad;
            if (angle <= maxRadians || angle < 1e-6f) return to;
            Vector3 axis = Vector3.Cross(from, to);
            if (axis.sqrMagnitude < 1e-10f) axis = normal;
            return Quaternion.AngleAxis(maxRadians * Mathf.Rad2Deg, axis.normalized) * from;
        }

        static Quaternion Aim(Vector3 from, Vector3 to, Vector3 hinge)
        {
            if (from.sqrMagnitude < 1e-12f || to.sqrMagnitude < 1e-12f) return Quaternion.identity;
            Vector3 f = from.normalized, t = to.normalized;
            if (Vector3.Dot(f, t) < -0.99999f)
            {
                Vector3 axis = Vector3.ProjectOnPlane(hinge, t);
                if (axis.sqrMagnitude < 1e-8f)
                    axis = Vector3.Cross(t, Mathf.Abs(t.y) < 0.9f ? Vector3.up : Vector3.right);
                axis.Normalize();
                return new Quaternion(axis.x, axis.y, axis.z, 0f);
            }
            return Quaternion.FromToRotation(from, to);
        }
    }
}
