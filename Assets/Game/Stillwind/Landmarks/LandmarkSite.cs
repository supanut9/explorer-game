using System;
using UnityEngine;

namespace Stillwind
{
    /// <summary>What all six landmarks have in common. Asleep they stir now and then to catch the eye. Waking them is a moment with a
    /// film, but the change itself runs on its own clock, so skipping the film never leaves anything half done. On load they
    /// stand the way Progress remembers them.</summary>
    public abstract class LandmarkSite : MonoBehaviour
    {
        const float FirstStir = 1.2f;

        public abstract Landmark Id { get; }
        /// <summary>Its page in the journal, which also gives the title.</summary>
        protected abstract string Page { get; }
        /// <summary>It stirs in its sleep while somebody is closer than this.</summary>
        protected virtual float StirRange => 48f;
        /// <summary>Somebody has their hands on it right now, so it does not stir.</summary>
        protected virtual bool AtWork => false;

        /// <summary>True from the moment it wakes, while its film is still playing.</summary>
        public bool IsAwake { get; private set; }
        /// <summary>Seconds since it woke; very large when it already was awake on load.</summary>
        public float Since { get; private set; }
        /// <summary>Metres from the nearer of the player and the camera.</summary>
        protected float Distance { get; private set; } = 1000f;
        /// <summary>Metres from the player alone.</summary>
        protected float PlayerDistance { get; private set; } = 1000f;

        static readonly LandmarkSite[] s_Sites = new LandmarkSite[6];
        bool ready, wanted;
        float nextStir, toastBy = -1f;
        Action filmDone;

        /// <summary>The landmark in the scene, or null.</summary>
        public static LandmarkSite Of(Landmark l) => s_Sites[(int)l];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Forget() => Array.Clear(s_Sites, 0, s_Sites.Length);

        /// <summary>Find the moving parts and create effects. Runs once.</summary>
        protected abstract void Build();
        /// <summary>Put everything in its sleeping or its awake place at once, without sounds. Also cancels whatever was going on.</summary>
        protected abstract void Settle(bool awake);
        /// <summary>The first instant of waking.</summary>
        protected abstract void OnWake();
        /// <summary>Every frame. dt is never 0 and never above 0.05.</summary>
        protected abstract void Tick(float dt);
        /// <summary>A small sign of life in its sleep.</summary>
        protected abstract void Stir();
        /// <summary>The film of its waking.</summary>
        private protected abstract void Shoot(LandmarkFilm film);

        void Awake()
        {
            s_Sites[(int)Id] = this;
            Build();
        }

        void OnEnable()
        {
            Progress.Reset += Restore;
            Progress.LandmarkWoken += Woken;
        }

        void OnDisable()
        {
            Progress.Reset -= Restore;
            Progress.LandmarkWoken -= Woken;
        }

        protected virtual void OnDestroy() { if (s_Sites[(int)Id] == this) s_Sites[(int)Id] = null; }

        void Start()
        {
            WakeZones.Ensure();
            ready = true;
            Restore();
        }

        void Restore()
        {
            if (!ready) return;
            IsAwake = Progress.IsAwake(Id);
            Since = IsAwake ? 10000f : 0f;
            toastBy = -1f;
            wanted = false;
            nextStir = Time.time + FirstStir;
            Settle(IsAwake);
        }

        // Somebody else woke it through Progress, for example a test: do the change, skip the film.
        void Woken(Landmark l)
        {
            if (l != Id || IsAwake || !ready) return;
            wanted = false;
            IsAwake = true;
            Since = 0f;
            OnWake();
        }

        /// <summary>Wakes the landmark the way the player does: progress, sound, film and message.</summary>
        public void WakeUp()
        {
            if (IsAwake) return;
            // Behind a photo, a page of the journal or another film nobody would see it. It keeps until the player is back.
            if (!Game.Playing) { wanted = true; return; }
            wanted = false;
            IsAwake = true;
            Since = 0f;
            Progress.Wake(Id);
            Progress.Discover(Page);
            Sfx.Play2D("wake_small");
            OnWake();
            var film = new LandmarkFilm();
            Shoot(film);
            toastBy = Time.time + film.Seconds + 1.5f; // in case nobody tells us the film is over
            film.Play(filmDone ??= Announce);
        }

        /// <summary>The first words about it when it has just woken.</summary>
        protected virtual string Remark => "It is awake.";

        void Announce()
        {
            if (toastBy < 0f) return;
            toastBy = -1f;
            int left = 6 - Progress.WokenCount;
            string body = left <= 0 ? "All six are awake." : left == 1 ? Remark + " One place is still asleep." : $"{Remark} {left} places are still asleep.";
            Hud.Screen?.Toast(Journal.TryGet(Page, out var d) ? d.Title : name, body);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (!ready || dt <= 0f) return;
            if (wanted && Game.Playing) WakeUp();
            Since += dt;
            if (toastBy >= 0f && Time.time > toastBy && (Cam.Rig == null || !Cam.Rig.InFilm)) Announce();
            var here = transform.position;
            PlayerDistance = Player.Exists ? Vector3.Distance(Player.Current.Position, here) : 1000f;
            var rig = Cam.Rig;
            var cam = rig != null ? rig.Camera : null;
            Distance = cam != null ? Mathf.Min(PlayerDistance, Vector3.Distance(cam.transform.position, here)) : PlayerDistance;
            if (!IsAwake)
            {
                if (Distance > StirRange || !Game.Playing || AtWork) nextStir = Mathf.Max(nextStir, Time.time + FirstStir);
                else if (Time.time > nextStir)
                {
                    nextStir = Time.time + UnityEngine.Random.Range(10f, 20f);
                    Stir();
                }
            }
            Tick(Mathf.Min(dt, 0.05f));
        }
    }
}
