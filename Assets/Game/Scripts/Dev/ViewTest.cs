#if DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Yol
{
    /// seat: getting in and out of the cab, picture by picture, from the own eyes and from outside.
    /// map: the page with the skills in different states.
    public partial class AutoTest
    {
        IEnumerator SeatViews(int seat)
        {
            GameSession.Instance.HostLan();
            yield return Until(() => Me, 5, "hosting");
            yield return new WaitForSeconds(1.2f);
            // around the front to the other door
            if (seat == 1) foreach (var way in new Vector3[] { new(-2.6f, 0, 4.6f), new(2.6f, 0, 4.6f) }) yield return WalkTo(way);
            foreach (bool own in new[] { true, false })
            {
                string how = own ? "own" : "out";
                yield return WalkTo(DoorSpot(seat));
                if (!Car.IsDoorOpen(seat)) yield return Use(() => DoorPanel(seat), "Kapıyı aç");
                yield return new WaitForSeconds(.7f);
                yield return Use(() => Car.SeatAnchors[seat].position + Vector3.up * .15f, seat == 0 ? "Direksiyona geç" : "Koltuğa otur");
                yield return Film($"seat{seat}_{how}_in", own, seat, () => Me.Car);
                yield return Use(() => Gap(seat), "Kamyondan in");
                yield return Film($"seat{seat}_{how}_off", own, seat, () => !Me.Car);
                yield return new WaitForSeconds(.4f);
                Vector3 l = Car.transform.InverseTransformPoint(Me.transform.position);
                Check(Mathf.Abs(l.x) > 1.05f && Mathf.Abs(l.y) < .8f, $"standing beside the truck at {l}");
                Vector3 before = Me.transform.position;
                next.Move = Vector2.up;
                yield return new WaitForSeconds(.5f);
                next.Move = Vector2.zero;
                Check(Vector3.Distance(before, Me.transform.position) > .5f, "walks on after getting out");
            }
        }

        /// Slow motion, so taking the pictures does not change what is on them.
        IEnumerator Film(string name, bool own, int seat, Func<bool> begun)
        {
            yield return Until(begun, 2, name);
            Transform head = Me.Body.GetComponentsInChildren<Transform>(true).First(t => t.name == "Head" && !t.GetComponent<Renderer>());
            Time.timeScale = .12f;
            if (!own)
            {
                shotCamera = () => (Car.transform.TransformPoint(new Vector3(Side(seat) * 4.6f, 2.6f, 4.2f)), Car.transform.TransformPoint(new Vector3(Side(seat) * .9f, 1.5f, 1)));
                Me.Body.SetOwnerView(false);
            }
            float start = Time.time, gap = 0, step = 0, turn = 0;
            Vector3 last = Camera.main.transform.position;
            Quaternion lastTurn = Camera.main.transform.rotation;
            int shots = 0;
            while (Time.time < start + .85f)
            {
                yield return new WaitForEndOfFrame();
                Transform cam = Camera.main.transform;
                gap = Mathf.Max(gap, Vector3.Distance(cam.position, head.position));
                if (Time.deltaTime > 0) (step, turn) = (Mathf.Max(step, Vector3.Distance(cam.position, last) / Time.deltaTime), Mathf.Max(turn, Quaternion.Angle(cam.rotation, lastTurn) / Time.deltaTime));
                (last, lastTurn) = (cam.position, cam.rotation);
                if (Time.time >= start + shots * .1f) ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(outDir, $"{name}_{shots++}.png"));
                yield return null;
            }
            Time.timeScale = 1;
            shotCamera = null;
            Me.Body.SetOwnerView(true);
            if (own) Check(gap < .32f, $"{name}: the eyes stay in the head (at most {gap:0.00} m off, {step:0.0} m/s, {turn:0} degrees/s)");
            yield return new WaitForSeconds(.3f);
        }

        IEnumerator MapViews()
        {
            GameSession.Instance.HostLan();
            yield return Until(() => Me, 5, "hosting");
            yield return new WaitForSeconds(1);
            var book = FindFirstObjectByType<Hud>().Book;
            var mine = Me.Skills;
            IEnumerator See(string name, int at)
            {
                float end = Time.time + .5f;
                while (Time.time < end) { book.DevPoint(at); yield return null; }
                yield return Shot(name);
            }
            book.Set(true);
            yield return See("map_new", (int)Skill.HeavyFoot);
            mine.DevGain(Branch.Driver, 60); mine.DevGain(Branch.Trader, 300); mine.DevGain(Branch.Porter, 20); mine.DevGain(Branch.Fixer, 5);
            yield return See("map_ready", 100);
            book.DevChoose(Skill.QuickShift);
            Check(!mine.Has(Skill.QuickShift), "nothing is learned before the one it follows");
            book.DevChoose(Skill.HeavyFoot);
            Check(mine.Has(Skill.HeavyFoot) && mine.Points(0) == 1, "learned the first, one point left");
            yield return new WaitForSeconds(.2f);
            yield return Shot("map_paving");
            yield return new WaitForSeconds(.3f);
            yield return Shot("map_ring");
            foreach (var s in new[] { Skill.GoodEye, Skill.Bargain, Skill.SharpEars, Skill.HardSell, Skill.FairWord, Skill.QuickShift, Skill.FirmGrip }) { book.DevChoose(s); yield return null; }
            Check(Enumerable.Range(5, 5).All(i => mine.Has((Skill)i)), "a whole branch learned");
            yield return new WaitForSeconds(1);
            yield return See("map_some", (int)Skill.TieMoving);
            yield return See("map_open", (int)Skill.Thrifty);
            yield return See("map_known", (int)Skill.FairWord);
            // what the page costs while it is open
            int n = 0;
            Application.targetFrameRate = -1;
            float from = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup < from + 2) { n++; yield return null; }
            float with = 2000f / n;
            book.Set(false);
            yield return new WaitForSeconds(.5f);
            (n, from) = (0, Time.realtimeSinceStartup);
            while (Time.realtimeSinceStartup < from + 2) { n++; yield return null; }
            Log($"BENCH frame {with:0.00} ms with the map open, {2000f / n:0.00} ms without");
        }
    }
}
#endif
