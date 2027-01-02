using UnityEngine;

namespace Yol
{
    /// Poses the whole character in code: waddling walk, a belly that swings along, sitting, hands on the wheel, feet on the
    /// pedals and reaching for door handles. Local and remote players run the same code, so what
    /// you see when you look down is what your friends see from outside.
    public class PlayerBody : MonoBehaviour
    {
        class Bone
        {
            public Transform T;
            public Vector3 Pos;       // bind position in root space
            public Quaternion Rot;    // bind rotation in root space
        }

        class Limb
        {
            public Bone Upper, Lower, End;
            public float LenUpper, LenLower;
            public Vector3 BindUpper, BindLower, BindPole;
            public Vector3 BindFinger, BindPalm;
        }

        public Renderer[] AccentRenderers;
        public Renderer HeadRenderer;
        public Material[] AccentMaterials;

        /// Short legs take many small steps. Every so many of them make one that is heard and felt; counted here.
        public float Strides { get; private set; }
        const int QuickSteps = 3;

        public Vector3 HipsBind => hips.Pos;
        /// Of someone standing upright.
        public float EyeHeight => head.Pos.y + EyeFromHead.y;

        [Header("Waddle")]
        [Tooltip("Degrees the body tips over the foot it stands on, and metres it shifts there")]
        public float Tip = 7;
        public float Shift = .035f;
        [Tooltip("How fast the player's own view follows the head on foot, per second. Slow leaves out the bobbing of every step")]
        public float ViewFollows = 8;
        [Tooltip("The belly on its spring: stiffness, damping, metres per m/s2, furthest swing")]
        public float BellyStiffness = 210, BellyDamping = 9, BellyWeight = 1.5f, BellyMost = .035f;

        Bone hips, spine, belly, chest, neck, head;
        Vector3 bellyAt, bellySpeed, hipsBefore, hipsSpeed;
        readonly Limb[] arms = new Limb[2], legs = new Limb[2]; // 0 left, 1 right
        readonly Bone[] fingers = new Bone[2], tips = new Bone[2];
        readonly float[] closed = new float[2];
        [Header("Hands")]
        [Tooltip("Degrees the fingers close around something, at the knuckles and at their joints")]
        public Vector2 Curl = new(30, 34);
        Vector3 calmHead, calmerHead;
        readonly Vector3[] calmShoulder = new Vector3[2];
        bool calm;
        float phase, moveBlend, air, seatPose;
        Vector3 smoothVelocity;
        readonly Vector3[] footPos = new Vector3[2];

        Transform reachTarget;
        float reachTime = 1;
        int reachArm;

        /// Back: a fridge, on straps over the shoulders.
        public enum Carry { Nothing, Small, Big, Back }
        /// Set by the player before every pose.
        public Carry Carrying;
        /// Half the width of the big thing in both hands.
        public float CarryWidth = .2f;
        /// How far its middle is in front of the belly.
        public float CarryDeep;
        Item braced;
        float bracePose;
        public bool Down;
        float gripPose, bigPose, backPose, downPose, aimPitch, consumeTime = 1;
        const float ConsumeSeconds = 1.3f;
        readonly Vector3[] handPos = new Vector3[2], handFinger = new Vector3[2], handPalm = new Vector3[2];

        static readonly Vector3 EyeFromHead = new(0, .135f, .105f);

        void Awake() => Bind();

        void Bind()
        {
            if (hips != null) return;
            hips = Get("Hips"); spine = Get("Spine"); belly = Get("Belly"); chest = Get("Chest"); neck = Get("Neck"); head = Get("Head");
            for (int i = 0; i < 2; i++)
            {
                string s = i == 0 ? "_L" : "_R";
                arms[i] = MakeLimb(Get("UpperArm" + s), Get("LowerArm" + s), Get("Hand" + s), Vector3.back);
                legs[i] = MakeLimb(Get("Thigh" + s), Get("Shin" + s), Get("Foot" + s), Vector3.forward);
                fingers[i] = Get("Fingers" + s);
                tips[i] = Get("Tips" + s);
                Vector3 d = arms[i].BindLower;
                arms[i].BindFinger = d;
                arms[i].BindPalm = i == 0 ? new Vector3(-d.y, d.x, 0) : new Vector3(d.y, -d.x, 0);
                footPos[i] = legs[i].End.Pos;
            }
        }

        Bone Get(string name)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
                if (t.name == name && !t.GetComponent<Renderer>())
                    return new Bone
                    {
                        T = t, Pos = transform.InverseTransformPoint(t.position),
                        Rot = Quaternion.Inverse(transform.rotation) * t.rotation
                    };
            throw new MissingReferenceException("Bone " + name);
        }

        static Limb MakeLimb(Bone a, Bone b, Bone c, Vector3 pole) => new()
        {
            Upper = a, Lower = b, End = c, LenUpper = (b.Pos - a.Pos).magnitude, LenLower = (c.Pos - b.Pos).magnitude,
            BindUpper = (b.Pos - a.Pos).normalized, BindLower = (c.Pos - b.Pos).normalized, BindPole = pole
        };

        public void SetOwnerView(bool own)
        {
            // Your own head would block the camera, but it should still cast a shadow.
            HeadRenderer.shadowCastingMode = own ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
        }

        Renderer[] parts;
        bool outside;

        /// While the own view is on its way into the head it would see a body without one, so then there is only its shadow.
        public void SeenFromOutside(bool yes)
        {
            if (yes == outside) return;
            outside = yes;
            parts ??= System.Array.FindAll(GetComponentsInChildren<Renderer>(true), r => r != HeadRenderer && r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.On);
            foreach (var r in parts) r.shadowCastingMode = yes ? UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly : UnityEngine.Rendering.ShadowCastingMode.On;
        }

        public void SetColor(int slot)
        {
            foreach (var r in AccentRenderers)
            {
                var m = r.sharedMaterials;
                for (int i = 0; i < m.Length; i++)
                    if (System.Array.IndexOf(AccentMaterials, m[i]) >= 0) m[i] = AccentMaterials[slot % AccentMaterials.Length];
                r.sharedMaterials = m;
            }
        }

        /// Reach for a handle; arm 0 left, 1 right.
        public void Reach(Transform target, int arm)
        {
            reachTarget = target;
            reachArm = arm;
            reachTime = 0;
        }

        /// Leans against goods on the truck's bed, both hands on them.
        public void Brace(Item it)
        {
            if (it) braced = it;
            bracing = it;
        }

        bool bracing;

        /// Bring the held item to the mouth.
        public void Consume() => consumeTime = 0;
        public bool Consuming => consumeTime < 1;
        float Sip => Mathf.SmoothStep(0, 1, Mathf.Clamp01(Mathf.Sin(Mathf.Clamp01(consumeTime) * Mathf.PI) * 1.5f));

        /// Pose of a small item in the right hand.
        public void GripPose(ItemInfo item, out Vector3 position, out Quaternion rotation)
        {
            Vector3 at = handPos[1] + handFinger[1] * .075f + handPalm[1] * (item.Grip + .022f);
            Quaternion local = Quaternion.LookRotation(Vector3.ProjectOnPlane(handFinger[1], Vector3.up), Vector3.up) * Quaternion.Euler(-55 * Sip - item.Tilt, 0, 0);
            position = transform.TransformPoint(at - local * Vector3.up * item.GripHeight);
            rotation = transform.rotation * local;
        }

        /// Pose of a big item between both hands.
        public void CarryPose(ItemInfo item, out Vector3 position, out Quaternion rotation)
        {
            Vector3 at = (handPos[0] + handPos[1]) / 2 + (handFinger[0] + handFinger[1]) * .035f;
            position = transform.TransformPoint(at + new Vector3(0, -item.GripHeight, item.Deep));
            rotation = transform.rotation;
        }

        /// Pose of something as tall as its owner: upright on the back, its own back against theirs.
        public void BackPose(ItemInfo item, out Vector3 position, out Quaternion rotation)
        {
            Quaternion q = chest.T.rotation * Quaternion.Inverse(chest.Rot);
            position = chest.T.position + q * new Vector3(0, .42f - chest.Pos.y, -.185f - item.Size.z / 2);
            rotation = q * Quaternion.Euler(0, 180, 0);
        }

        /// A bag sits on the back, or between the feet of a passenger.
        public void BagPose(bool seated, out Vector3 position, out Quaternion rotation)
        {
            if (seated)
            {
                position = transform.TransformPoint(hips.Pos + new Vector3(0, -.24f, .52f));
                rotation = transform.rotation * Quaternion.Euler(-12, 180, 0);
                return;
            }
            rotation = chest.T.rotation * Quaternion.Inverse(chest.Rot);
            position = chest.T.position + rotation * new Vector3(0, -.245f, -.255f);
        }

        /// The whole world has been moved.
        public void Shifted(Vector3 by) => hipsBefore += by;

        /// Eye position in world space for the given look pitch. Leans forward slightly when looking
        /// down so the view clears the chest.
        public Vector3 Eye(float yaw, float pitch)
        {
            // Your own waddle would make you seasick, so on foot the view glides along behind it.
            Vector3 pivot = transform.TransformPoint(Vector3.Lerp(calmerHead, transform.InverseTransformPoint(head.T.position), Mathf.Max(seatPose, downPose)));
            Quaternion look = transform.rotation * Quaternion.Euler(0, yaw, 0) * Quaternion.Euler(pitch * .75f, 0, 0);
            // Beside a car window the eyes turn on the spot, so the glass and the pillar keep their distance.
            Vector3 eye = EyeFromHead;
            eye.z *= 1 - .4f * seatPose * Mathf.Abs(Mathf.Sin(yaw * Mathf.Deg2Rad));
            return pivot + look * eye;
        }

        public void Pose(float dt, Vector3 worldVelocity, bool grounded, Car car, int seat, float seatBlend, float yaw, float pitch)
        {
            Bind();
            bool seated = car;
            aimPitch = Mathf.Lerp(aimPitch, pitch, 1 - Mathf.Exp(-20 * dt));
            consumeTime = Mathf.Min(1, consumeTime + dt / ConsumeSeconds);
            gripPose = Mathf.MoveTowards(gripPose, Carrying == Carry.Small && !Down && (seat != 0 || Consuming) ? 1 : 0, dt * 5);
            bigPose = Mathf.MoveTowards(bigPose, Carrying == Carry.Big && !Down ? 1 : 0, dt * 5);
            backPose = Mathf.MoveTowards(backPose, Carrying == Carry.Back && !Down ? 1 : 0, dt * 3);
            float loaded = Mathf.SmoothStep(0, 1, backPose);
            bracePose = Mathf.MoveTowards(bracePose, bracing && !Down ? 1 : 0, dt * 5);
            // Fainting: fall on the back, or slump in the seat.
            downPose = Mathf.MoveTowards(downPose, Down ? 1 : 0, dt * 1.8f);
            float fallen = seated ? 0 : downPose * downPose * (3 - 2 * downPose);
            transform.localRotation = Quaternion.Euler(-88 * fallen, 0, 0);
            transform.localPosition = new Vector3(0, .21f, .78f) * fallen;
            float slump = seated ? downPose : 0;
            if (Down) { yaw = 0; pitch = seated ? 40 * slump : 0; }
            seatPose = seated ? Mathf.SmoothStep(0, 1, seatBlend) : Mathf.MoveTowards(seatPose, 0, dt * 5);
            Vector3 v = seated ? Vector3.zero : Quaternion.Inverse(transform.rotation) * worldVelocity;
            v.y = 0;
            smoothVelocity = Vector3.Lerp(smoothVelocity, v, 1 - Mathf.Exp(-14 * dt));
            float speed = smoothVelocity.magnitude;
            moveBlend = Mathf.Lerp(moveBlend, Mathf.Clamp01(speed / 1.2f), 1 - Mathf.Exp(-12 * dt));
            air = Mathf.MoveTowards(air, grounded || seated ? 0 : 1, dt * 6);
            float amp = Mathf.Lerp(.12f, .34f, Mathf.InverseLerp(.4f, 5.2f, speed)); // short legs, quick little steps
            phase = Mathf.Repeat(phase + speed / (4 * amp) * dt, 1);
            Strides = Mathf.Repeat(Strides + speed / (4 * amp) * dt * 2 / QuickSteps, 1000);

            // --- torso ---
            float bob = Mathf.Cos(phase * 4 * Mathf.PI) * .018f * moveBlend;
            // The left foot carries the body in the first half of the cycle: lean over it, then over the right one.
            float sway = Mathf.Sin(phase * 2 * Mathf.PI) * moveBlend * (1 - seatPose);
            float breathe = Mathf.Sin(Time.time * 1.7f) * .8f;
            float drop = (.02f + amp * .17f * moveBlend) * (1 - seatPose) + .02f * air + .06f * bracePose + .05f * loaded;
            float run = Mathf.InverseLerp(2.8f, 5.2f, speed);
            float twist = Mathf.Sin(phase * 2 * Mathf.PI) * 7 * moveBlend;
            float lean = run * 7 - 2 * moveBlend * (1 - run) + 11 * bracePose + 13 * loaded; // walks behind the belly
            Quaternion tip = Quaternion.Euler(0, 0, sway * Tip * (1 - seatPose));
            Quaternion qHips = tip * Quaternion.Euler(Mathf.Lerp(lean * .5f, -4, seatPose), -twist * .6f, 0);
            Quaternion qSpine = tip * Quaternion.Euler(Mathf.Lerp(lean, -6, seatPose) + 10 * slump, 0, 0);
            Quaternion qChest = Quaternion.Slerp(Quaternion.identity, tip, .7f) * Quaternion.Euler(Mathf.Lerp(lean, -3, seatPose) + 16 * slump + breathe + Mathf.Max(0, pitch) * .06f, twist, 0)
                * Quaternion.Euler(0, Mathf.Clamp(yaw, -70, 70) * .18f, 0);
            Quaternion qHead = Quaternion.Euler(0, Mathf.Clamp(yaw, -95, 95), 0) * Quaternion.Euler(pitch * .75f, 0, 0);
            hips.T.position = transform.TransformPoint(hips.Pos + new Vector3(-sway * Shift, bob - drop, 0));
            Set(hips, qHips); Set(spine, qSpine); Set(chest, qChest);
            Set(neck, Quaternion.Slerp(qChest, qHead, .5f)); Set(head, qHead);
            SwingBelly(dt, qSpine);
            Calm(dt);

            for (int i = 0; i < 2; i++)
            {
                PoseLeg(i, dt, amp, car, seat);
                PoseArm(i, dt, amp, car, seat);
            }
        }

        /// Where the head and the shoulders are without the steps: the view and what is held up in it go by these.
        void Calm(float dt)
        {
            float k = calm ? 1 - Mathf.Exp(-ViewFollows * dt) : 1;
            calm = true;
            Vector3 at = transform.InverseTransformPoint(head.T.position);
            at.x = Mathf.Lerp(0, at.x, downPose); // from side to side it does not follow at all
            calmHead = Vector3.Lerp(calmHead, at, k);
            calmerHead = Vector3.Lerp(calmerHead, calmHead, k); // twice, so nothing of a step is left
            for (int i = 0; i < 2; i++) calmShoulder[i] = Vector3.Lerp(calmShoulder[i], transform.InverseTransformPoint(arms[i].Upper.T.position), k);
        }

        /// The belly is a weight on a spring that lags behind the hips: on steps, landings and bumpy roads.
        void SwingBelly(float dt, Quaternion turn)
        {
            if (dt <= 0) return;
            Vector3 now = (hips.T.position - hipsBefore) / dt, push = transform.InverseTransformDirection(now - hipsSpeed) / dt;
            // Getting in, being moved or a long frame is no swing.
            if (now.sqrMagnitude > 60 * 60 || dt > .1f) push = Vector3.zero;
            (hipsBefore, hipsSpeed) = (hips.T.position, Vector3.Lerp(hipsSpeed, now, 1 - Mathf.Exp(-30 * dt)));
            push = Vector3.ClampMagnitude(push, 12);
            for (float left = Mathf.Min(dt, .1f); left > 0; left -= .008f)
            {
                float h = Mathf.Min(left, .008f);
                bellySpeed += (-BellyStiffness * bellyAt - BellyDamping * bellySpeed - push * BellyWeight) * h;
                bellyAt = Vector3.ClampMagnitude(bellyAt + bellySpeed * h, BellyMost);
            }
            Set(belly, turn);
            belly.T.position = transform.TransformPoint(transform.InverseTransformPoint(spine.T.position) + turn * (belly.Pos - spine.Pos) + bellyAt);
        }

        void PoseLeg(int i, float dt, float amp, Car car, int seat)
        {
            float side = i == 0 ? -1 : 1;
            // walk: half the cycle planted and sliding back, half swinging forward
            float c = Mathf.Repeat(phase + (i == 0 ? 0 : .5f), 1);
            Vector3 dir = smoothVelocity.sqrMagnitude > .01f ? smoothVelocity.normalized : Vector3.forward;
            float along, lift = 0, tilt = 0;
            if (c < .5f) along = Mathf.Lerp(amp, -amp, c * 2);
            else
            {
                float t = (c - .5f) * 2;
                along = Mathf.Lerp(-amp, amp, t * t * (3 - 2 * t));
                lift = Mathf.Sin(t * Mathf.PI) * (.07f + amp * .28f);
                tilt = Mathf.Sin(t * Mathf.PI * 1.1f + .2f) * 28 * (1 - t) - 12 * t * t;
            }
            Vector3 foot = legs[i].End.Pos + (dir * along + Vector3.up * lift) * moveBlend;
            foot += new Vector3(side * .01f, .16f, i == 0 ? .14f : -.10f) * air;
            Quaternion rot = Quaternion.Euler((tilt * dir.z) * moveBlend + 18 * air, side * 17, 0); // toes out like a duck
            Vector3 pole = new Vector3(side * .34f, 0, 1);

            if (seatPose > 0 && car)
            {
                Vector3 hip = hips.Pos;
                bool driver = seat == 0;
                Vector3 s = hip + new Vector3(side * .13f, -.145f, seat < 2 ? .60f : .47f);
                Quaternion sr = Quaternion.Euler(-14, side * 8, 0);
                if (driver)
                {
                    Vector3 ctl = car.Controls;
                    if (i == 1)
                    {
                        Vector3 gas = transform.InverseTransformPoint(car.PedalGas.position), brake = transform.InverseTransformPoint(car.PedalBrake.position);
                        s = Vector3.Lerp(gas, brake, ctl.z) + new Vector3(0, .035f, -.135f + .02f * Mathf.Max(ctl.y, ctl.z));
                        sr = Quaternion.Euler(Mathf.Lerp(-38, -20, Mathf.Max(ctl.y, ctl.z)), 5, 0);
                    }
                    else
                    {
                        // Resting beside the clutch, and on it while the gear changes.
                        float on = Mathf.SmoothStep(0, 1, car.Clutch / Car.FootFinds);
                        s = Vector3.Lerp(hip + new Vector3(-.18f, -.13f, .53f), transform.InverseTransformPoint(car.PedalClutch.position) + new Vector3(0, .035f, -.135f), on);
                        s.y += Mathf.Sin(on * Mathf.PI) * .05f; // lifted onto it, not dragged
                        sr = Quaternion.Slerp(sr, Quaternion.Euler(Mathf.Lerp(-36, -18, car.ClutchDown), -4, 0), on);
                    }
                }
                footPos[i] = Vector3.Lerp(footPos[i], s, 1 - Mathf.Exp(-(driver && i == 0 ? 40 : 16) * dt));
                foot = Vector3.Lerp(foot, seatPose < 1 ? s : footPos[i], seatPose);
                rot = Quaternion.Slerp(rot, sr, seatPose);
                pole = Vector3.Slerp(pole, new Vector3(side * (driver ? .42f : .25f), 1, .35f), seatPose);
            }
            else footPos[i] = foot;

            Solve(legs[i], foot, pole, Quaternion.identity, false);
            legs[i].End.T.rotation = transform.rotation * rot * legs[i].End.Rot;
        }

        void PoseArm(int i, float dt, float amp, Car car, int seat)
        {
            float side = i == 0 ? -1 : 1;
            bool seated = car;
            float swing = Mathf.Sin((phase + (i == 0 ? .5f : 0)) * 2 * Mathf.PI + 1.2f) * moveBlend;
            float run = Mathf.InverseLerp(2.8f, 5.2f, smoothVelocity.magnitude);
            Vector3 shoulder = transform.InverseTransformPoint(arms[i].Upper.T.position);
            Vector3 hand = shoulder + new Vector3(side * .19f, Mathf.Lerp(-.425f, -.26f, run) + Mathf.Abs(swing) * .03f, .05f + swing * (.10f + amp * .35f) + run * .20f); // around the belly
            hand += new Vector3(side * .16f, .16f, .04f) * air;
            Vector3 finger = Vector3.Slerp(new Vector3(side * .30f, -1, .22f + swing * .3f).normalized, new Vector3(-side * .25f, .35f, 1).normalized, run);
            Vector3 palm = new Vector3(-side, 0, -.1f);
            Vector3 pole = new Vector3(side * .35f, -.2f, -1);
            float fist = 0;

            if (seatPose > 0 && car)
            {
                Vector3 sp, sf, sn, spole = new Vector3(side * .75f, -1, -.15f);
                if (seat == 0)
                {
                    WheelGrip(car, side, out sp, out sf, out sn);
                    if (i == 1 && !Down) ShiftGrip(car, ref sp, ref sf, ref sn);
                    fist = Down ? 0 : seatPose;
                }
                else
                {
                    sp = hips.Pos + new Vector3(side * .16f, .235f, .27f);
                    sf = new Vector3(-side * .15f, .30f, 1).normalized;
                    sn = new Vector3(-side * .15f, -1, .30f).normalized;
                }
                hand = Vector3.Lerp(hand, sp, seatPose);
                finger = Vector3.Slerp(finger, sf, seatPose);
                palm = Vector3.Slerp(palm, sn, seatPose);
                pole = Vector3.Slerp(pole, spole, seatPose);
            }

            if (gripPose > 0 && i == 1)
            {
                // Held where its owner can see it, following the view.
                float g = Mathf.SmoothStep(0, 1, gripPose);
                Quaternion aim = Quaternion.Euler(Mathf.Clamp(aimPitch, -45, 45) * .55f, 0, 0);
                // Looking down, the arm sinks so it does not cover what is on the ground.
                float low = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(8, 50, aimPitch));
                Vector3 held = calmShoulder[i] + aim * new Vector3(.02f, Mathf.Lerp(.015f, -.20f, low), Mathf.Lerp(.42f, .37f, low));
                Vector3 mouth = transform.InverseTransformPoint(head.T.position) + new Vector3(.075f, -.06f, .20f);
                hand = Vector3.Lerp(hand, Vector3.Lerp(held, mouth, Sip), g);
                finger = Vector3.Slerp(finger, Vector3.Slerp(aim * new Vector3(-.22f, .12f, 1).normalized, new Vector3(-.5f, .35f, .55f).normalized, Sip), g);
                palm = Vector3.Slerp(palm, new Vector3(-1, 0, -.25f).normalized, g);
                pole = Vector3.Slerp(pole, new Vector3(.5f, -1, -.35f), g);
            }
            if (bigPose > 0)
            {
                float g = Mathf.SmoothStep(0, 1, bigPose);
                Vector3 middle = hips.Pos + (seated ? new Vector3(0, .32f, .33f) : new Vector3(0, .17f, .37f));
                // A wheel is so big that it has to go down and forward for its owner to see where it belongs.
                if (CarryDeep > 0) middle += new Vector3(0, -.03f, -.02f);
                else if (CarryWidth > .3f) middle += new Vector3(0, -.05f - .16f * Mathf.InverseLerp(5, 40, aimPitch), .05f);
                hand = Vector3.Lerp(hand, middle + new Vector3(side * CarryWidth, 0, -.05f), g);
                finger = Vector3.Slerp(finger, new Vector3(-side * .1f, -.15f, 1).normalized, g);
                palm = Vector3.Slerp(palm, new Vector3(-side, 0, .1f).normalized, g);
                pole = Vector3.Slerp(pole, new Vector3(side * .7f, -.6f, -.6f), g);
            }

            if (backPose > 0)
            {
                // Both hands on the straps in front of the chest.
                float g = Mathf.SmoothStep(0, 1, backPose);
                Quaternion q = Quaternion.Inverse(transform.rotation) * chest.T.rotation * Quaternion.Inverse(chest.Rot);
                Vector3 strap = transform.InverseTransformPoint(chest.T.position) + q * new Vector3(side * .150f, .055f, .225f);
                Vector3 across = q * new Vector3(-side, .30f, .10f).normalized, chestward = q * new Vector3(-side * .1f, 0, -1).normalized;
                hand = Vector3.Lerp(hand, strap - across * .085f - chestward * .036f, g);
                finger = Vector3.Slerp(finger, across, g);
                palm = Vector3.Slerp(palm, chestward, g);
                pole = Vector3.Slerp(pole, new Vector3(side * .8f, -1, -.1f), g);
                fist = Mathf.Max(fist, g);
            }

            if (bracePose > 0 && braced && braced.Info.Goods)
            {
                // On both edges of the side that is nearest, as high as a chest.
                float g = Mathf.SmoothStep(0, 1, bracePose), tall = braced.Info.Size.y;
                Vector3 goods = transform.InverseTransformPoint(braced.transform.position), to = new Vector3(goods.x, 0, goods.z).normalized;
                Vector3 across = Vector3.Cross(Vector3.up, to);
                Vector3 at = goods + Vector3.up * Mathf.Min(tall * .92f, .95f) - to * (braced.Info.Size.x * .5f + .02f) + across * (side * .19f);
                hand = Vector3.Lerp(hand, at, g);
                finger = Vector3.Slerp(finger, (to + Vector3.up * .55f).normalized, g);
                palm = Vector3.Slerp(palm, to, g);
                pole = Vector3.Slerp(pole, new Vector3(side * .8f, -.7f, -.4f), g);
            }

            if (reachTarget && reachArm == i && reachTime < 1)
            {
                reachTime += dt / .65f;
                float w = Mathf.Sin(Mathf.Clamp01(reachTime) * Mathf.PI);
                w = Mathf.SmoothStep(0, 1, Mathf.Clamp01(w * 1.25f));
                Vector3 t = transform.InverseTransformPoint(reachTarget.position), d = (t - shoulder).normalized;
                hand = Vector3.Lerp(hand, t - d * .10f, w);
                finger = Vector3.Slerp(finger, d, w);
                palm = Vector3.Slerp(palm, Vector3.Cross(d, Vector3.up) * side * -1, w);
                pole = Vector3.Slerp(pole, new Vector3(side * .6f, -1, -.3f), w);
                fist = Mathf.Lerp(fist, .4f, w);
            }

            (handPos[i], handFinger[i], handPalm[i]) = (hand, finger.normalized, palm.normalized);
            Quaternion hr = Quaternion.LookRotation(finger, palm) * Quaternion.Inverse(Quaternion.LookRotation(arms[i].BindFinger, arms[i].BindPalm));
            Solve(arms[i], hand, pole, hr, true);
            arms[i].End.T.rotation = transform.rotation * hr * arms[i].End.Rot;
            closed[i] = Mathf.Lerp(closed[i], fist, 1 - Mathf.Exp(-22 * dt));
            Vector3 hinge = Vector3.Cross(arms[i].BindFinger, arms[i].BindPalm);
            Set(fingers[i], hr * Quaternion.AngleAxis(Curl.x * closed[i], hinge));
            Set(tips[i], hr * Quaternion.AngleAxis((Curl.x + Curl.y) * closed[i], hinge));
        }

        void WheelGrip(Car car, float side, out Vector3 pos, out Vector3 finger, out Vector3 palm)
        {
            Quaternion toRoot = Quaternion.Inverse(transform.rotation) * car.transform.rotation;
            Vector3 axis = toRoot * car.SteeringAxis;                    // from the wheel toward the driver
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, axis).normalized;
            Vector3 right = Vector3.Cross(axis, up);
            if (right.x < 0) right = -right;
            // Both hands keep their place on the rim and turn with it all the way.
            float a = (side > 0 ? 4 : 176) - car.SteeringWheelAngle;
            Vector3 radial = right * Mathf.Cos(a * Mathf.Deg2Rad) + up * Mathf.Sin(a * Mathf.Deg2Rad);
            Vector3 centre = transform.InverseTransformPoint(car.SteeringWheel.position);
            finger = (-axis * .92f - radial * .25f).normalized;
            palm = Vector3.ProjectOnPlane(-radial, finger).normalized;
            pos = centre + radial * RimRadius - finger * .088f - palm * .040f; // the rim lies in the crook of the fingers
        }

        /// Radius of the steering wheel in ArtSource/truck.py.
        const float RimRadius = .212f;

        /// The right hand leaves the rim for the gear knob and goes along with it.
        void ShiftGrip(Car car, ref Vector3 pos, ref Vector3 finger, ref Vector3 palm)
        {
            if (car.ShiftHand <= 0) return;
            float w = Mathf.SmoothStep(0, 1, car.ShiftHand);
            Quaternion toRoot = Quaternion.Inverse(transform.rotation) * car.transform.rotation;
            Vector3 f = toRoot * new Vector3(.12f, -.42f, 1).normalized, p = Vector3.ProjectOnPlane(toRoot * new Vector3(-.25f, -1, 0), f).normalized;
            Vector3 knob = transform.InverseTransformPoint(car.GearKnob.position) - f * .078f - p * .050f;
            // In a small arc over the rim, not through it.
            pos = Vector3.Lerp(pos, knob, w) + toRoot * new Vector3(0, .035f, -.05f) * Mathf.Sin(w * Mathf.PI);
            finger = Vector3.Slerp(finger, f, w).normalized;
            palm = Vector3.Slerp(palm, p, w).normalized;
        }

        void Set(Bone b, Quaternion delta) => b.T.rotation = transform.rotation * delta * b.Rot;

        void Solve(Limb l, Vector3 target, Vector3 pole, Quaternion endDelta, bool twistLower)
        {
            Vector3 a = transform.InverseTransformPoint(l.Upper.T.position), d = target - a;
            float dist = Mathf.Clamp(d.magnitude, .08f, (l.LenUpper + l.LenLower) * .998f);
            Vector3 n = d.normalized;
            pole = Vector3.ProjectOnPlane(pole, n).normalized;
            float along = (l.LenUpper * l.LenUpper - l.LenLower * l.LenLower + dist * dist) / (2 * dist);
            float h = Mathf.Sqrt(Mathf.Max(0, l.LenUpper * l.LenUpper - along * along));
            Vector3 mid = a + n * along + pole * h, end = a + n * dist;
            Vector3 u = (mid - a).normalized, w = (end - mid).normalized;
            l.Upper.T.rotation = transform.rotation * Frame(u, pole, l.BindUpper, l.BindPole) * l.Upper.Rot;
            Vector3 lowerUp = pole;
            if (twistLower) // share the wrist rotation with the forearm so the cuff does not pinch
            {
                Vector3 q = Vector3.ProjectOnPlane(endDelta * l.BindPole, w), p0 = Vector3.ProjectOnPlane(pole, w);
                if (q.sqrMagnitude > .05f) lowerUp = Vector3.Slerp(p0.normalized, q.normalized, .5f);
            }
            l.Lower.T.rotation = transform.rotation * Frame(w, lowerUp, l.BindLower, l.BindPole) * l.Lower.Rot;
        }

        static Quaternion Frame(Vector3 dir, Vector3 up, Vector3 bindDir, Vector3 bindUp)
            => Quaternion.LookRotation(dir, up) * Quaternion.Inverse(Quaternion.LookRotation(bindDir, bindUp));
    }
}
