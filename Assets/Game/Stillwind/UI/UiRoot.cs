using UnityEngine;
using UnityEngine.UIElements;
using Cursor = UnityEngine.Cursor;

namespace Stillwind
{
    /// <summary>The whole interface in one component: put it on an empty object. It builds every screen, begins with the title, and
    /// decides who has the keys, the pointer and the flow of time.</summary>
    [DefaultExecutionOrder(500)] // after the player and the camera have moved
    [DisallowMultipleComponent]
    public sealed class UiRoot : MonoBehaviour
    {
        /// <summary>Set before the scene loads to begin in the game itself: no title, no film, and no saved journey is read or written.</summary>
        public static bool SkipTitle;

        UIDocument document;
        VisualElement root;
        HudScreen hud;
        PhotoMode photo;
        JournalScreen journal;
        PauseMenu pause;
        SettingsPage settings;
        CreditsPage credits;
        TitleScreen title;
        GettingReady ready;
        float usualPace = 1f, usualStep = 0.02f, pace = 1f, nextWarning;
        bool holdsTime;
        int tongue;

        void Awake()
        {
            UiPaper.Open();
            PanelSettings panel = Resources.Load<PanelSettings>("Stillwind/Panel");
            var sheet = Resources.Load<StyleSheet>("Stillwind/Stillwind");
            if (panel == null || sheet == null)
            {
                Debug.LogError("Stillwind's interface needs Panel.asset and Stillwind.uss in Assets/UI/Resources/Stillwind.");
                enabled = false;
                return;
            }
            // The robots have the interface drawn into a picture that is wiped first. On the screen the same wipes away the island, and once it had been saved like that.
            if (panel.targetTexture == null) panel.clearColor = false;
            var paper = new GameObject("Interface");
            paper.SetActive(false);
            paper.transform.SetParent(transform, false);
            document = paper.AddComponent<UIDocument>();
            document.panelSettings = panel;
            paper.SetActive(true);
            root = document.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            root.StretchToParentSize();
            root.styleSheets.Add(sheet);

            // what comes later lies on top
            VisualElement play = Ui.Box("screen", root), camera = Ui.Box("screen", root), book = Ui.Box("screen", root), rest = Ui.Box("screen", root),
                front = Ui.Box("screen", root), options = Ui.Box("screen", root), dark = Ui.Box("screen", root);
            hud = new HudScreen(play, dark);
            photo = new PhotoMode(camera, this, HideAll) { Closed = ToPlay };
            journal = new JournalScreen(book) { Closed = ToPlay };
            settings = new SettingsPage(options);
            pause = new PauseMenu(rest, settings) { Resume = ToPlay, OpenJournal = ToJournal, OpenPhoto = ToPhoto, Rest = ToRest };
            credits = new CreditsPage(options);
            title = new TitleScreen(front, settings, credits);
            ready = new GettingReady(dark);

            Game.ModeChanged += Changed;
            Progress.Discovered += Keep;
            Progress.LandmarkWoken += Keep;
            Progress.WhaleWoken += Keep;
            Settings.Changed += Suit;
        }

        /// <summary>Larger words, the calm camera and another language take effect at once.</summary>
        void Suit()
        {
            Comfort.Apply(root);
            if (tongue == Settings.Language) return;
            tongue = Settings.Language;
            root.EnableInClassList("thai", Lingo.Thai);
            root.Query<KeyLine>().ForEach(k => k.Again()); // first: they throw their old pieces away
            root.Query<Phrase>().ForEach(p => p.Again());
            hud.Again();
        }

        void Start()
        {
            if (SkipTitle)
            {
                SaveSystem.Quiet = true;
                Game.Enter(GameMode.Play);
                return;
            }
            SaveSystem.LoadSettings();
            SaveSystem.Load(); // the island behind the title is the one you left
            hud.Fade(1f, 0f);
            ready.Begin(() =>
            {
                if (!title.Open) title.Enter();
                hud.Fade(0f, 2.6f);
            });
            Game.Enter(GameMode.Title);
            if (Island.Ready) journal.Build(); // seven hundred little things: better now, in the dark, than when somebody opens it
        }

        void OnDestroy()
        {
            if (hud == null) return;
            Game.ModeChanged -= Changed;
            Progress.Discovered -= Keep;
            Progress.LandmarkWoken -= Keep;
            Progress.WhaleWoken -= Keep;
            Settings.Changed -= Suit;
            photo.Remove();
            hud.Close();
            LetTimeGo();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void OnApplicationQuit()
        {
            if (hud == null) return;
            SaveSystem.Autosave();
            if (settings.Open) SaveSystem.SaveSettings(); // closed with the sheet still on the table
            SaveSystem.Flush();
            PhotoAlbum.Flush();
        }

        void OnApplicationPause(bool paused)
        {
            if (!paused || hud == null) return;
            SaveSystem.Autosave();
            SaveSystem.Flush();
        }

        void Keep(Discovery d) => SaveSystem.Autosave();
        void Keep(Landmark l) => SaveSystem.Autosave();
        void Keep() => SaveSystem.Autosave();

        // ---- from one screen to another
        void Changed(GameMode before, GameMode now)
        {
            hud.ModeChanged(now);
            Suit();
            if (now != GameMode.Photo) photo.Drop();
            if (now != GameMode.Journal) journal.Leave();
            if (now != GameMode.Paused) pause.Leave();
            if (now == GameMode.Title && !title.Open && !ready.Busy) title.Enter();
        }

        void ToPlay() => Game.Enter(GameMode.Play);

        void ToJournal() => Read(false);

        void Read(bool map)
        {
            Game.Enter(GameMode.Journal);
            journal.Enter(map);
        }

        void ToPhoto()
        {
            if (photo.Enter()) Game.Enter(GameMode.Photo);
            else ToPlay();
        }

        void ToPause()
        {
            SaveSystem.Autosave();
            Game.Enter(GameMode.Paused);
            pause.Enter();
        }

        void ToRest()
        {
            pause.Leave();
            Journey.Rest();
        }

        void HideAll(bool hide) => Ui.Show(root, !hide);

        // ---- every frame
        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            UiPaper.Tick();
            IslandMap.Tick();
            Journey.Tick(Time.deltaTime);
            settings.Tick(dt); // the sheet on top hears the keys first
            credits.Tick(dt);
            pause.Tick(dt);
            journal.Tick(dt);
            photo.Tick(dt);
            title.Tick(dt);
            ready.Tick();
            if (Game.Mode == GameMode.Play)
            {
                SaveSystem.Tick(Time.deltaTime);
                if (SaveSystem.Trouble && Time.unscaledTime > nextWarning)
                {
                    nextWarning = Time.unscaledTime + 300f;
                    hud.Hint("Your game can't be saved right now. Is the disk full?", 8f);
                }
                Listen();
            }
            else if (Game.Mode != GameMode.Film) GameInput.PadLost = false; // nothing runs away in a menu
            Breathe(dt);
            Point();
        }

        void LateUpdate()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            title.Look(dt);
            photo.Look(dt);
            hud.Tick(dt);
        }

        void Listen()
        {
            if (Cam.Rig != null && Cam.Rig.InFilm) return;
            if (hud.Shut) return; // somebody is being carried or falls asleep. A page would stop the time, and the dark would stay above it
            if (GameInput.PadLost || UiKeys.Down(GameInput.Pause)) { GameInput.PadLost = false; UiKeys.Swallow(); ToPause(); }
            else if (UiKeys.Down(GameInput.Journal)) { UiKeys.Swallow(); ToJournal(); }
            // a thumb that waves or takes a picture slips to the right arrow of the cross
            else if (UiKeys.Down(GameInput.Map) && !UiKeys.Held(GameInput.Emote) && !UiKeys.Held(GameInput.Photo)) { UiKeys.Swallow(); Read(true); }
            else if (UiKeys.Down(GameInput.Photo) && !hud.Dark) { UiKeys.Swallow(); ToPhoto(); }
        }

        /// <summary>Time stands still while you read and nearly still while you take a picture. It slows down and picks up again,
        /// it never just stops.</summary>
        void Breathe(float dt)
        {
            float goal = Game.Mode == GameMode.Photo ? photo.Pace : Game.Mode == GameMode.Journal || Game.Mode == GameMode.Paused ? 0f : 1f;
            if (!holdsTime)
            {
                if (goal >= 1f) return; // nobody else's clock is touched without need
                holdsTime = true;
                usualPace = Time.timeScale;
                usualStep = Time.fixedDeltaTime;
                pace = 1f;
            }
            pace = Mathf.MoveTowards(pace, goal, dt / (goal < pace ? 0.16f : 0.3f));
            if (pace >= 1f && goal >= 1f) { LetTimeGo(); return; }
            Time.timeScale = usualPace * pace;
            Time.fixedDeltaTime = usualStep * Mathf.Clamp(pace, 0.1f, 1f);
        }

        void LetTimeGo()
        {
            if (!holdsTime) return;
            holdsTime = false;
            Time.timeScale = usualPace;
            Time.fixedDeltaTime = usualStep;
        }

        /// <summary>There is a pointer on the screen. While one walks about the mouse turns the view and points nowhere.</summary>
        internal static bool Points { get; private set; }

        void Point()
        {
            // The camera minds the pointer as well, later in the frame and without knowing about photographs: the two pulled it to and fro.
            if (Cam.Rig is CameraRig rig) rig.Feel.ownPointer = false;
            GameInput.Follow();
            GameMode mode = Game.Mode;
            bool free = settings.Open || mode == GameMode.Journal || mode == GameMode.Paused || (mode == GameMode.Title && !title.Resting) || (mode == GameMode.Photo && photo.Pointer);
            Points = free;
            if (!Application.isFocused) return; // another window has it now
            CursorLockMode wish = free || mode == GameMode.Title ? CursorLockMode.None : CursorLockMode.Locked;
            bool show = free && !GameInput.Gamepad;
            GameInput.Compare();
            if (Cursor.lockState != wish) Cursor.lockState = wish;
            if (Cursor.visible != show) Cursor.visible = show;
        }
    }
}
