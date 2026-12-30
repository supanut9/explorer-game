using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Stillwind
{
    /// <summary>The very first start on a computer: the graphics driver translates every recipe there is (see StateList), which can take half a minute. Until then the
    /// island is not drawn at all. One line says why it is dark, and a thread grows from left to right. On all later starts it is over so soon that the line stays away.</summary>
    sealed class GettingReady
    {
        const float Patience = 0.8f, Worth = 3f; // seconds in the dark that need no explanation, and how much longer it has to take for one
        readonly VisualElement root, thread;
        Camera eye;
        int sees;
        float begun, before, seen, length; // in real time: these pictures come slowly, and other clocks count such a picture short
        bool told;
        Action after;

        public GettingReady(VisualElement layer)
        {
            root = Ui.Box("ready", layer);
            Ui.Text("Getting the island ready. The first time takes a little longer.", "ready-line", UiFont.Line, root);
            thread = Ui.Box("ready-thread", root);
            Ui.Show(root, false);
        }

        public bool Busy => after != null;

        /// <summary>Keeps the world undrawn until everything is prepared, then calls 'then'.</summary>
        public void Begin(Action then)
        {
            after = then;
            begun = before = Time.realtimeSinceStartup;
            seen = length = 0f;
            told = false;
            root.style.opacity = 0f;
            Ui.Show(root, true);
            eye = Ui.Eye;
            if (eye == null) return;
            sees = eye.cullingMask;
            eye.cullingMask = 0;
        }

        public void Tick()
        {
            if (after == null) return;
            float now = Time.realtimeSinceStartup, dt = Mathf.Min(now - before, 0.3f), age = now - begun, share = StateList.Share;
            before = now;
            told |= age > Patience && age * (1f - share) > Worth * share; // at this pace it takes that long
            seen = Mathf.MoveTowards(seen, told ? 1f : 0f, dt / 0.6f);
            root.style.opacity = seen;
            length = Mathf.MoveTowards(length, share, dt * 1.5f);
            thread.style.width = Length.Percent(100f * length);
            if (!StateList.Ready) return;
            if (eye != null) eye.cullingMask = sees;
            Ui.Show(root, false);
            Action then = after;
            after = null;
            then();
        }
    }
}
