using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>The explorer's camera. The world holds its breath, and you walk around the moment until it looks right.</summary>
    sealed class PhotoMode
    {
        const float Reach = 25f, Above = 0.35f, Body = 0.2f, SlowPace = 0.12f, WideLens = 16f, LongLens = 120f, Near = 0.5f, Far = 120f;
        static readonly string[] s_Poses = { "none", "wave", "cheer", "sit", "stretch" };
        static readonly string[] s_Eyes = { "forward", "at the camera" };
        static readonly string[] s_Worlds = { "slow", "stopped" };
        static readonly RaycastHit[] s_Hits = new RaycastHit[16];

        readonly MonoBehaviour host;
        readonly Action<bool> hideAll;
        readonly VisualElement root, card, words, flash, naming;
        readonly UiDrawing finder;
        readonly Label subject;
        readonly KeyLine keys;
        readonly PhotoLooks looks;
        readonly Polaroid print;
        readonly UiFocus focus = new UiFocus { ArrowsOnly = true, Wrap = true };
        readonly InkRow[] rows;
        readonly InkChoice look, pose, eyes, world;
        readonly InkSlider zoom, tilt, sharp, blur, light, hour;
        readonly InkTick thirds;
        readonly InkButton more, less, hide, away, folder;
        readonly InkRow[] rare;
        UiMove seen, aside, burst;

        Camera eye;
        Vector3 at, speed, centre, homeAt, carried, partAt;
        Quaternion homeTurn, partTurn;
        float yaw, pitch, seenYaw, seenPitch, seenTilt, seenFov, homeFov, partFov, homeHour, partHour, chosenHour, seenHour, back, backTime, run, nextLook, nextGather, sharpAt, telling, waited;
        bool open, leaving, hidden, pointer, shooting, clockStopped, padLegend, lines, all;
        int struck, film;
        string inView;
        Func<Texture2D> capture = ScreenCapture.CaptureScreenshotAsTexture; // null comes back when the computer does not hand the screen out

        /// <summary>From the moment the camera comes out until it is put away.</summary>
        public bool Open => open;
        /// <summary>The mouse moves a pointer instead of the view.</summary>
        public bool Pointer => open && pointer && !hidden && !leaving;
        /// <summary>How fast the world should go on, 0..1.</summary>
        public float Pace => !open || leaving || run > 0f ? 1f : world.Index == 1 ? 0f : SlowPace;
        /// <summary>The camera is back where it was, the game can go on.</summary>
        public Action Closed;

        public PhotoMode(VisualElement layer, MonoBehaviour host, Action<bool> hideAll)
        {
            this.host = host;
            this.hideAll = hideAll;
            looks = new PhotoLooks(host.transform);
            root = Ui.Box("screen aside", layer);
            finder = Ui.Dress(new UiDrawing(Finder), "fill", root);
            words = Ui.Box("screen", root);
            naming = Ui.Box("photo-subject", words);
            subject = Ui.Text("", "strip photo-subject-text", UiFont.Hand, naming);
            Ui.Show(naming, false);
            keys = new KeyLine("photo-keys", "photo-hint", UiFont.Serif, words) { Does = Does };
            keys.RegisterCallback<GeometryChangedEvent>(e => naming.style.bottom = 50f + Mathf.Max(42f, e.newRect.height)); // on a narrow screen the keys take two lines

            card = Ui.Dress(Ui.Loose(new VisualElement()), "photo-card", root);
            Ui.Shadow(card, 26f, 8f, 0.42f);
            Ui.Box("fill card photo-paper", card).style.backgroundImage = UiPaper.Card;
            Ui.Text("The Camera", "photo-title", UiFont.Italic, card);
            look = new InkChoice("Colours", "dial", PhotoLooks.Names, card) { Picked = i => looks.Choose(i) };
            pose = new InkChoice("Pose", "dial", s_Poses, card) { Picked = Strike };
            zoom = new InkSlider("Zoom", "dial", 0.04f, v => Mathf.RoundToInt(Millimetres(v)) + " mm", card);
            blur = new InkSlider("Blur", "dial", 0.1f, v => v < 0.05f ? "none" : Mathf.RoundToInt(v * 10f).ToString(), card);
            more = new InkButton("More", "dial", card) { Chosen = () => Unfold(true) };
            folder = new InkButton("Open the photo folder", "dial", card) { Chosen = PhotoAlbum.Open };
            eyes = new InkChoice("Eyes look", "dial", s_Eyes, card) { Picked = _ => run = Mathf.Max(run, 0.6f) };
            tilt = new InkSlider("Tilt", "dial", 1f / 45f, v => Mathf.RoundToInt(Degrees(v)) + "\u00B0", card);
            sharp = new InkSlider("Focus", "dial", 0.04f, Distance, card);
            light = new InkSlider("Brightness", "dial", 0.05f, v => Stops(v).ToString("+0.0;-0.0;0", System.Globalization.CultureInfo.InvariantCulture), card);
            hour = new InkSlider("Time of day", "dial", 1f / 48f, v => UiWords.ClockTime(v * 23.99f), card) { Moved = v => { chosenHour = v * 23.99f; run = Mathf.Max(run, 0.05f); } };
            world = new InkChoice("Time", "dial", s_Worlds, card);
            thirds = new InkTick("Grid lines", "dial", card);
            hide = new InkButton("Hide this menu", "dial", card) { Chosen = () => Hide(true) };
            less = new InkButton("Less", "dial", card) { Chosen = () => Unfold(false) };
            away = new InkButton("Close the camera", "dial", card) { Chosen = Leave, ChooseSound = "ui_back" };
            rows = new InkRow[] { look, pose, zoom, blur, more, folder, eyes, tilt, sharp, light, hour, world, thirds, hide, less, away };
            rare = new InkRow[] { eyes, tilt, sharp, light, hour, world, thirds, hide, less };
            foreach (InkRow r in rows) focus.Add(r);

            flash = Ui.Box("screen photo-flash", root);
            print = new Polaroid(root);
            Ui.Show(flash, false);
            Ui.Show(root, false);
        }

        // ---- what the dials mean
        static float Millimetres(float v) => WideLens * Mathf.Pow(LongLens / WideLens, v);
        static float Fov(float v) => 2f * Mathf.Atan(12f / Millimetres(v)) * Mathf.Rad2Deg; // a frame 24 mm high
        static float ZoomFor(float fov) => Mathf.Clamp01(Mathf.Log(12f / Mathf.Tan(Mathf.Clamp(fov, 5f, 120f) * 0.5f * Mathf.Deg2Rad) / WideLens) / Mathf.Log(LongLens / WideLens));
        static float Degrees(float v) { float d = (v - 0.5f) * 90f; return Mathf.Abs(d) < 1.1f ? 0f : d; }
        static float Stops(float v) => Mathf.Abs(v - 0.5f) < 0.02f ? 0f : (v - 0.5f) * 4f;
        static float Metres(float v) => Near * Mathf.Pow(Far / Near, v);
        static string Distance(float v)
        {
            if (v < 0.02f) return "auto";
            float m = Metres(v);
            return m < 9.95f ? m.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m" : Mathf.RoundToInt(m) + " m";
        }

        // ---- taking the camera out
        /// <summary>False when there is nothing to look through.</summary>
        public bool Enter()
        {
            eye = Ui.Eye;
            if (open || eye == null || !Player.Exists) return false;
            open = true;
            leaving = hidden = pointer = shooting = false;
            IPlayer me = Player.Current;
            Transform t = eye.transform;
            at = homeAt = t.position;
            homeTurn = t.rotation;
            homeFov = seenFov = eye.fieldOfView;
            Vector3 e = homeTurn.eulerAngles;
            yaw = seenYaw = e.y;
            pitch = seenPitch = Mathf.DeltaAngle(0f, e.x);
            seenTilt = Mathf.Clamp(Mathf.DeltaAngle(0f, e.z), -45f, 45f);
            speed = carried = Vector3.zero;
            centre = Middle();
            homeHour = chosenHour = seenHour = Clock.Hour;
            SaveSystem.RealHour = homeHour;
            clockStopped = Clock.Paused;
            Clock.Paused = true;
            run = telling = 0f;
            inView = null;
            nextLook = nextGather = 0f;
            sharpAt = Vector3.Distance(at, centre);

            bool standing = me.State == MoveState.Ground;
            look.Show(0);
            pose.Show(struck = 0);
            eyes.Show(0);
            zoom.Show(ZoomFor(homeFov));
            tilt.Show(seenTilt / 90f + 0.5f);
            sharp.Show(0f);
            blur.Show(0f);
            light.Show(0.5f);
            hour.Show(homeHour / 23.99f);
            // somebody who runs or flies is caught in the act; around somebody who stands, life goes on slowly
            world.Show(standing && me.Velocity.sqrMagnitude < 1f ? 0 : 1);
            thirds.Show(false);
            pose.Asleep = !standing;
            pose.EnableInClassList("asleep", !standing);
            looks.Begin(eye);

            Ui.Show(root, true);
            Ui.Show(words, true);
            seen.Set(0f);
            seen.Go(1f, 0.45f);
            aside.Set(0f);
            Apply(0f);
            Unfold(false);
            focus.Active = true;
            focus.Focus(look, true);
            subject.text = "";
            Ui.Show(naming, false);
            padLegend = !GameInput.Gamepad;
            Legend();
            Sfx.Play2D("ui_accept", 0.6f, 1.1f);
            return true;
        }

        void Legend()
        {
            if (padLegend == GameInput.Gamepad) { keys.Refresh(); return; }
            padLegend = GameInput.Gamepad;
            Write();
        }

        void Write()
        {
            keys.Set(GameInput.Gamepad
                ? all ? "[Shutter] take a photo   [Move] move   [Down] [Up] down, up   [NextFilter] next colours   [Arrows] menu   [Journal] hide the menu   [Back] close"
                    : "[Shutter] take a photo   [Move] move   [Arrows] menu   [Back] close"
                : pointer ? "[Shutter] take a photo   [Move] move   [Zoom] zoom   [Journal] [RightButton] look around with the mouse   [Back] close"
                : all ? "[Shutter] take a photo   [Move] move   [Down] [Up] down, up   [Zoom] zoom   [NextFilter] next colours   [Arrows] menu   [Journal] [RightButton] use the mouse in the menu   [Back] close"
                : "[Shutter] take a photo   [Move] move   [Zoom] zoom   [Arrows] menu   [Journal] [RightButton] use the mouse in the menu   [Back] close");
        }

        /// <summary>As long as the mouse moves a pointer, the keys at the lower edge are buttons too.</summary>
        Action Does(UiKey k)
        {
            if (!Pointer || shooting) return null;
            switch (k)
            {
                case UiKey.Shutter: return Snap;
                case UiKey.NextFilter: return () => look.Nudge(1);
                case UiKey.Arrows: return focus.Next;
                case UiKey.Journal: case UiKey.RightButton: return () => Point(false);
                case UiKey.Back: return PutAway;
                default: return null; // walking and the wheel have no single press
            }
        }

        /// <summary>The mouse moves a pointer from now on, or the view again.</summary>
        void Point(bool on)
        {
            pointer = on;
            Write();
        }

        void PutAway()
        {
            Sfx.Play2D("ui_back", 0.7f);
            Leave();
        }

        /// <summary>The few rows most people need, or every one of them.</summary>
        void Unfold(bool on)
        {
            all = on;
            foreach (InkRow r in rare) Ui.Show(r, on);
            Ui.Show(more, !on);
            Ui.Show(folder, !on && PhotoAlbum.Any);
            Write();
            if (focus.Active && open) focus.Focus(on ? eyes : more, true);
        }

        /// <summary>Starts to put the camera away. Closed is called when it is back in its place.</summary>
        public void Leave()
        {
            if (!open || leaving) return;
            leaving = true;
            focus.Active = false;
            partAt = eye.transform.position;
            partTurn = eye.transform.rotation;
            partFov = eye.fieldOfView;
            partHour = seenHour;
            back = Comfort.CalmCamera ? 1f : 0f; // some want no view that flies by itself
            backTime = 0.5f + 0.02f * Mathf.Min(Vector3.Distance(partAt, homeAt + carried), Reach);
            looks.Choose(0);
            looks.Light = 0f;
            looks.Blur = 0f;
            seen.Go(0f, 0.3f);
        }

        /// <summary>Everything back at once, for the rare moment when the story goes on by itself.</summary>
        public void Drop()
        {
            if (!open) return;
            open = leaving = false;
            film++; // whatever is still being taken comes too late
            Bare(false);
            focus.Active = false;
            looks.End();
            Clock.Hour = homeHour;
            Clock.Paused = clockStopped;
            SaveSystem.RealHour = null;
            print.Hide();
            Ui.Show(root, false);
        }

        void Finish()
        {
            eye.transform.SetPositionAndRotation(homeAt + carried, homeTurn);
            eye.fieldOfView = homeFov;
            Drop();
            Closed?.Invoke();
        }

        public void Remove() { Drop(); looks.Remove(); }

        // ---- dials that do something at once
        void Strike(int i)
        {
            // there is no way back to a moment that has passed, so the first word is stepped over
            if (i == 0) pose.Show(i = struck == 1 ? s_Poses.Length - 1 : 1);
            struck = i;
            if (Player.Exists) Player.Current.Emote(s_Poses[i]);
            run = 0.95f; // time to raise a hand
        }

        void Hide(bool on)
        {
            hidden = on;
            if (on) pointer = false;
            focus.Active = !on;
            aside.Go(on ? 1f : 0f, 0.3f);
            Write();
        }

        // ---- every frame
        public void Tick(float dt)
        {
            if (!open) return;
            if (Cam.Rig != null && Cam.Rig.InFilm) { Drop(); Closed?.Invoke(); return; }
            run = Mathf.Max(0f, run - dt);
            if (burst.Step(dt)) { flash.style.opacity = burst.Now; Ui.Show(flash, burst.Now > 0f); }
            print.Tick(dt);
            bool moved = seen.Step(dt);
            if (aside.Step(dt) || moved) Apply(seen.Now * (1f - aside.Now));
            foreach (InkRow r in rows) r.Tick(dt);
            Legend();
            // the end of a picture never comes where nothing is drawn, and nobody may be left without a menu
            if (shooting && (waited += dt) > 1.5f) { film++; Bare(false); Say(NoPhoto); }
            if (telling > 0f && (telling -= dt) <= 0f) { inView = null; nextLook = 0f; Name(""); }
            if (leaving || shooting) return;
            Listen(dt);
            if (leaving || shooting || !open) return;
            looks.Light = Stops(light.Value);
            looks.Blur = blur.Value;
            if (telling <= 0f && Time.unscaledTime >= nextLook) { nextLook = Time.unscaledTime + 0.3f; Watch(); }
            if (eyes.Index == 1 && Player.Exists) Player.Current.LookAt(eye.transform.position, 0.5f);
            if (thirds.On == lines) return;
            lines = thirds.On;
            finder.MarkDirtyRepaint();
        }

        void Apply(float t)
        {
            finder.style.opacity = t;
            words.style.opacity = t;
            Ui.Move(card, (1f - UiEase.Out(t)) * -390f, 0f);
        }

        void Listen(float dt)
        {
            bool stop = UiKeys.Down(GameInput.Back) || UiKeys.Down(GameInput.Pause);
            if (hidden)
            {
                if (stop || UiKeys.Down(GameInput.Journal) || UiKeys.RightButton) { UiKeys.Swallow(); Hide(false); return; }
            }
            else
            {
                if (stop || (UiKeys.Down(GameInput.Photo) && !UiKeys.ByPad(GameInput.Photo)))
                {
                    UiKeys.Swallow();
                    PutAway();
                    return;
                }
                if (UiKeys.Down(GameInput.Journal) || UiKeys.RightButton)
                {
                    if (UiKeys.Down(GameInput.Journal) && UiKeys.ByPad(GameInput.Journal)) Hide(true);
                    else Point(!pointer);
                    UiKeys.Swallow();
                    return;
                }
                if (focus.Tick(dt)) return;
            }
            if (UiKeys.Down(GameInput.NextFilter)) look.Nudge(1);
            float roll = GameInput.Wheel(25f);
            if (roll != 0f) zoom.Show(zoom.Value + roll * 0.022f);
            if (UiKeys.Down(GameInput.Shutter) && !(pointer && UiKeys.ByMouse(GameInput.Shutter))) Snap();
        }

        /// <summary>Names what is in the picture, like a friend who looks over your shoulder.</summary>
        void Watch()
        {
            if (nextGather == 0f) { nextGather = 1f; PhotoSubjects.Gather(); } // the camera has just come out
            else PhotoSubjects.GatherOn();
            string id = PhotoSubjects.InView(eye);
            if (id == inView) return;
            inView = id;
            Name(id == null || !Journal.TryGet(id, out Discovery d) ? "" : Progress.Found(id) ? d.Title : "What is that?");
        }

        void Name(string words)
        {
            subject.text = words;
            Ui.Show(naming, subject.text.Length > 0);
        }

        /// <summary>Tells something about the camera itself, where otherwise the thing in front of it has its name.</summary>
        void Say(string line)
        {
            if (hidden) Hide(false);
            telling = 4f;
            Name(line);
        }

        // ---- the picture
        const string NoPhoto = "The photo did not come out. Please try once more.";

        void Snap()
        {
            if (shooting) return;
            if (PhotoAlbum.Crowded) { Say("One moment. The last photos are still being saved."); return; }
            waited = 0f;
            Sfx.Play2D("shutter", 0.9f); // now, and not when the picture is ready: in full size that takes a moment
            Bare(true);
            host.StartCoroutine(Shoot(++film));
        }

        /// <summary>For the picture itself: nothing of the interface, and every pixel.</summary>
        void Bare(bool on)
        {
            shooting = on;
            hideAll(on);
            Sharpness.Fine(on);
        }

        IEnumerator Shoot(int mine)
        {
            yield return null; // one frame without the interface
            yield return new WaitForEndOfFrame();
            if (mine != film) yield break; // given up, or the camera has been put away
            Texture2D shot = null;
            try { shot = capture(); }
            catch (Exception e) { Debug.LogException(e); }
            Bare(false);
            if (shot == null) { Say(NoPhoto); yield break; }
            burst.Set(0.9f);
            burst.Go(0f, 0.45f);
            flash.style.opacity = burst.Now;
            Ui.Show(flash, true);
            string id = PhotoSubjects.InView(eye), file = PhotoAlbum.Keep(shot.GetPixels32(), shot.width, shot.height, id, out string path);
            UnityEngine.Object.Destroy(shot);
            Ui.Show(folder, !all);
            bool known = id != null && Progress.Found(id) && Journal.TryGet(id, out _);
            Journal.TryGet(id ?? "", out Discovery page);
            print.Show(file, known ? page.Title : UiWords.Where(eye.transform.position), known ? "It goes on its page in the journal." : UiWords.Moment() + ".", "Kept in " + PhotoAlbum.Short(path));
            SaveSystem.Autosave();
        }

        // ---- the camera itself
        static Vector3 Middle() => Player.Exists ? Player.Current.Position + Vector3.up * 1.2f : Vector3.zero;

        /// <summary>After everything else has moved.</summary>
        public void Look(float dt)
        {
            if (!open) return;
            if (eye == null) { Drop(); Closed?.Invoke(); return; }
            // the explorer may still drift a little when time only slows down, and the picture goes along
            Vector3 now = Middle(), drift = now - centre;
            centre = now;
            if (drift.sqrMagnitude < 9f) { carried += drift; at += drift; partAt += drift; }
            if (leaving) { Return(dt); return; }

            Turn(dt);
            Walk(dt);
            seenTilt = UiEase.Toward(seenTilt, Degrees(tilt.Value), 0.05f, dt);
            seenFov = UiEase.Toward(seenFov, Fov(zoom.Value), 0.06f, dt);
            seenHour += Mathf.DeltaAngle(seenHour * 15f, chosenHour * 15f) / 15f * (1f - Mathf.Exp(-dt * 9f));
            Clock.Hour = Mathf.Repeat(seenHour, 24f);
            eye.transform.SetPositionAndRotation(at, Quaternion.Euler(seenPitch, seenYaw, seenTilt));
            eye.fieldOfView = seenFov;
            Focus(dt);
            looks.Tick(dt);
        }

        void Turn(float dt)
        {
            if (!Pointer || GameInput.Gamepad)
            {
                Vector2 v = GameInput.LookValue * (Settings.LookSpeed * Mathf.Clamp(seenFov / 55f, 0.15f, 1.2f));
                v *= GameInput.Gamepad ? 105f * dt : 2.2f;
                yaw += v.x;
                pitch = Mathf.Clamp(pitch + (Settings.InvertY ? v.y : -v.y), -86f, 86f);
            }
            seenYaw = UiEase.Toward(seenYaw, yaw, 0.03f, dt);
            seenPitch = UiEase.Toward(seenPitch, pitch, 0.03f, dt);
        }

        void Walk(float dt)
        {
            Vector2 m = UiKeys.Letters();
            float up = (UiKeys.Held(GameInput.Up) ? 1f : 0f) - (UiKeys.Held(GameInput.Down) ? 1f : 0f), pace = GameInput.Gamepad ? 4.6f : UiKeys.Held(GameInput.Sprint) ? 8f : 3.2f;
            Vector3 wish = Quaternion.Euler(seenPitch, seenYaw, 0f) * new Vector3(m.x, 0f, m.y) + Vector3.up * up;
            speed = UiEase.Toward(speed, wish * pace, 0.08f, dt);
            if (speed.sqrMagnitude > 1e-6f) at = Slide(at, speed * dt);
            Vector3 off = at - centre;
            if (off.sqrMagnitude > Reach * Reach) at = centre + off.normalized * Reach;
            if (Island.Ready) at.y = Mathf.Max(at.y, TitleFlight.Floor(at.x, at.z) + Above);
        }

        /// <summary>Moves until something is in the way and then along it.</summary>
        static Vector3 Slide(Vector3 from, Vector3 step)
        {
            Transform self = Player.Exists ? Player.Current.Root : null;
            for (int i = 0; i < 3; i++)
            {
                float length = step.magnitude;
                if (length < 1e-5f) break;
                Vector3 way = step / length, normal = Vector3.zero;
                float free = length;
                int n = Physics.SphereCastNonAlloc(from, Body, way, s_Hits, length + 0.02f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int k = 0; k < n; k++)
                {
                    RaycastHit h = s_Hits[k];
                    // distance 0 means that we are inside it already: then every way out is fine
                    if (h.distance <= 0f || h.distance - 0.02f >= free || (self != null && h.transform.IsChildOf(self))) continue;
                    free = Mathf.Max(h.distance - 0.02f, 0f);
                    normal = h.normal;
                }
                from += way * free;
                if (normal == Vector3.zero) break;
                step = Vector3.ProjectOnPlane(way * (length - free), normal);
            }
            return from;
        }

        /// <summary>Without a hand on the dial, whatever is in the middle is sharp.</summary>
        void Focus(float dt)
        {
            float goal = Metres(sharp.Value);
            if (sharp.Value < 0.02f)
            {
                goal = 60f;
                if (Physics.Raycast(at, eye.transform.forward, out RaycastHit hit, 200f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) goal = Mathf.Max(hit.distance, 0.4f);
            }
            sharpAt = Mathf.Exp(UiEase.Toward(Mathf.Log(Mathf.Max(sharpAt, 0.1f)), Mathf.Log(goal), 0.09f, dt));
            looks.Focus = sharpAt;
        }

        void Return(float dt)
        {
            back += dt / backTime;
            float t = UiEase.Smooth(back);
            eye.transform.SetPositionAndRotation(Vector3.Lerp(partAt, homeAt + carried, t), Quaternion.Slerp(partTurn, homeTurn, t));
            eye.fieldOfView = Mathf.Lerp(partFov, homeFov, t);
            Clock.Hour = Mathf.Repeat(partHour + Mathf.DeltaAngle(partHour * 15f, homeHour * 15f) / 15f * t, 24f);
            looks.Tick(dt);
            if (back >= 1f) Finish();
        }

        // ---- the view finder
        void Finder(Painter2D p, Rect r)
        {
            const float gap = 26f, arm = 44f;
            float l = r.xMin + gap, t = r.yMin + gap, e = r.xMax - gap, b = r.yMax - gap;
            for (int pass = 0; pass < 2; pass++)
            {
                UiInk.Pen(p, pass == 0 ? UiColor.Veil(UiColor.Dusk, 0.35f) : UiColor.Fade(UiColor.Cream, 0.92f), pass == 0 ? 5f : 2.4f);
                p.BeginPath();
                Corner(p, l, t, arm, arm);
                Corner(p, e, t, -arm, arm);
                Corner(p, l, b, arm, -arm);
                Corner(p, e, b, -arm, -arm);
                p.Stroke();
            }
            if (!lines) return;
            UiInk.Pen(p, UiColor.Fade(UiColor.Cream, 0.42f), 1.2f);
            p.BeginPath();
            for (int i = 1; i < 3; i++)
            {
                float x = r.xMin + r.width * i / 3f, y = r.yMin + r.height * i / 3f;
                p.MoveTo(new Vector2(x, r.yMin));
                p.LineTo(new Vector2(x, r.yMax));
                p.MoveTo(new Vector2(r.xMin, y));
                p.LineTo(new Vector2(r.xMax, y));
            }
            p.Stroke();
        }

        static void Corner(Painter2D p, float x, float y, float dx, float dy)
        {
            p.MoveTo(new Vector2(x, y + dy));
            p.QuadraticCurveTo(new Vector2(x + dx * 0.04f, y + dy * 0.2f), new Vector2(x, y));
            p.QuadraticCurveTo(new Vector2(x + dx * 0.3f, y + dy * 0.03f), new Vector2(x + dx, y));
        }
    }

    /// <summary>A fresh print. It drops out of the view with the photograph already on it, says where that is kept and slides away.</summary>
    sealed class Polaroid
    {
        const float Width = 286f, Height = 330f, Right = 46f, Low = 74f, Stay = 4.6f;

        readonly VisualElement parent, card, picture, pale;
        readonly Label title, note, where;
        string file;
        bool lost;
        float age = -1f;
        Texture2D shown;
        Vector2 far;

        public Polaroid(VisualElement layer)
        {
            parent = layer;
            card = Ui.Dress(Ui.Loose(new VisualElement { pickingMode = PickingMode.Ignore }), "print", layer);
            Ui.Shadow(card, 30f, 10f, 0.46f);
            Ui.Box("fill card", card).style.backgroundImage = UiPaper.Card;
            VisualElement window = Ui.Box("print-window", card);
            picture = Ui.Box("fill view-photo", window);
            pale = Ui.Box("fill print-pale", window);
            title = Ui.Text("", "print-title", UiFont.Hand, card);
            note = Ui.Text("", "print-note", UiFont.Hand, card);
            where = Ui.Text("", "print-where", UiFont.Serif, card);
            Ui.Show(card, false);
        }

        public void Show(string photograph, string heading, string remark, string place)
        {
            if (file != photograph) PhotoAlbum.LetGo(file);
            file = photograph;
            lost = false;
            title.text = heading;
            note.text = remark;
            where.text = place;
            age = 0f;
            shown = null;
            picture.style.backgroundImage = StyleKeyword.None;
            Develop();
            Rect r = parent.layout;
            far = new Vector2(-(r.width * 0.5f - Right - Width * 0.5f), -(r.height * 0.5f - Low - Height * 0.5f));
            Ui.Show(card, true);
            Place();
        }

        public void Hide()
        {
            age = -1f;
            shown = null;
            picture.style.backgroundImage = StyleKeyword.None; // the album may let go of it
            PhotoAlbum.LetGo(file);
            Ui.Show(card, false);
        }

        public void Tick(float dt)
        {
            if (age < 0f) return;
            age += dt;
            if (!lost && PhotoAlbum.Lost(file)) { lost = true; where.text = "The disk would not take this one. It may be full."; }
            Develop();
            if (age > 0.62f + Stay + 0.7f) { Hide(); return; }
            Place();
        }

        /// <summary>The first look at it is a coarse one, made at once. The good print takes its place a moment later, in the same picture.</summary>
        void Develop()
        {
            Texture2D t = PhotoAlbum.Print(file);
            if (t != shown) { shown = t; if (t != null) picture.style.backgroundImage = t; }
            pale.style.opacity = shown == null ? 1f : 0.55f * (1f - UiEase.Smooth(age / 0.7f));
        }

        void Place()
        {
            float home = UiEase.Smooth(age / 0.62f), gone = UiEase.In((age - 0.62f - Stay) / 0.7f);
            card.style.opacity = Mathf.Clamp01(age / 0.1f);
            Ui.Size(card, Mathf.Lerp(2.5f, 1f, home));
            Ui.Turn(card, Mathf.Lerp(-1f, 3.4f, home) + gone * 7f);
            Ui.Move(card, far.x * (1f - home) + gone * (Width + Right + 70f), far.y * (1f - home) + gone * 40f + Mathf.Sin(home * Mathf.PI) * 26f);
        }
    }
}
