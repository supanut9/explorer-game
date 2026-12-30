using System;
using UnityEngine;

namespace Stillwind
{
    // Gestures: short movements of arms, back and head laid over whatever the body is doing.
    public sealed partial class HumanRig
    {
        sealed class Clip
        {
            public readonly string Name;
            public readonly float[] Keys;
            /// <summary>Right arm, left arm, needs a body that stands still.</summary>
            public readonly bool Right, Left, Still;
            public readonly float Smile, Eyes, Mouth, Brow, Shrug;
            /// <summary>Spot on the head the right palm goes to, from the head joint, for the time between In and Out seconds from the ends. Rub moves it up and down.</summary>
            public Vector3 Touch;
            public float In, Out, Rub;
            /// <summary>Both hands go to this spot instead, from the chest joint and mirrored for the left. A negative x crosses the arms.</summary>
            public Vector3 Meet;
            public bool Meets;
            /// <summary>Degrees the forearms roll until the palms face up.</summary>
            public float PalmUp;
            /// <summary>The body shakes: degrees, and radians a second.</summary>
            public float Shake, Rate;
            /// <summary>Where the right elbow points while the hand is at its spot.</summary>
            public Vector3 Elbow = new Vector3(1f, -0.45f, 0.25f);
            public float Length => Keys[Keys.Length - Columns];
            public Clip(string name, bool right, bool left, bool still, float smile, float eyes, float mouth, float brow, float shrug, float[] keys)
            { Name = name; Right = right; Left = left; Still = still; Smile = smile; Eyes = eyes; Mouth = mouth; Brow = brow; Shrug = shrug; Keys = keys; }
        }

        const int Columns = 20;
        /// <summary>Seconds into the "throw" gesture at which the hand lets go.</summary>
        public const float ThrowRelease = 0.36f;

        // time | right arm: forward, outward, elbow in, elbow bend, wrist to palm, wrist to thumb | left arm the same | body: turn, bend, lean left, rise | head: turn, down, lean left
        static readonly Clip[] s_Clips =
        {
            new Clip("wave", true, false, false, 0.9f, 0f, 0.25f, 0.5f, 0f, new[] {
                0f, 24,55,-55,80,0,0, 0,0,0,0,0,0, 0,0,0,0, 0,-2,-3,
                .24f, 10,113,-86,60,-8,0, 0,0,0,0,0,0, -3,-2,4,.004f, 0,-4,-8,
                .44f, 10,116,-86,18,10,0, 0,0,0,0,0,0, -3,-2,5,.006f, 0,-4,-9,
                .64f, 10,112,-86,68,-10,0, 0,0,0,0,0,0, -4,-2,4,.004f, 0,-4,-7,
                .84f, 10,116,-86,18,10,0, 0,0,0,0,0,0, -3,-2,5,.006f, 0,-4,-9,
                1.04f, 10,112,-86,68,-10,0, 0,0,0,0,0,0, -4,-2,4,.004f, 0,-4,-7,
                1.26f, 10,115,-86,24,8,0, 0,0,0,0,0,0, -3,-2,4,.004f, 0,-3,-8,
                1.50f, 14,92,-74,58,0,0, 0,0,0,0,0,0, -2,-1,2,0, 0,-2,-4,
                1.95f, 14,30,-20,44,4,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0 }),
            new Clip("cheer", true, true, false, 1f, 0.25f, 0.75f, 0.8f, 0.5f, new[] {
                0f, 34,26,10,98,0,0, 34,26,10,98,0,0, 0,9,0,-.055f, 0,4,0,
                .22f, 6,134,-60,10,-10,0, 6,130,-60,14,-10,0, 0,-9,0,.050f, 0,-15,0,
                .44f, 14,108,-70,46,0,0, 14,106,-70,44,0,0, 3,1,2,-.030f, 4,-6,3,
                .62f, 6,137,-60,6,-10,0, 6,134,-60,8,-10,0, 0,-9,0,.052f, 0,-15,0,
                .84f, 14,108,-70,46,0,0, 14,106,-70,44,0,0, -3,1,-2,-.030f, -4,-6,-3,
                1.02f, 6,138,-60,6,-10,0, 6,135,-60,8,-10,0, 0,-9,0,.054f, 0,-15,0,
                1.36f, 6,128,-56,16,0,0, 6,126,-56,18,0,0, 0,-5,0,.018f, 0,-10,0,
                1.85f, 8,34,0,30,6,0, 8,34,0,30,6,0, 0,0,0,0, 0,0,0 }),
            new Clip("stretch", true, true, true, 0.4f, 0.95f, 0.35f, 0.4f, 0.9f, new[] {
                0f, 24,20,20,60,6,0, 24,20,20,60,6,0, 0,3,0,0, 0,4,0,
                .55f, 34,82,-50,96,0,0, 34,78,-50,100,0,0, 0,-2,0,.005f, 0,-4,0,
                1.10f, -8,134,-60,20,-20,0, -8,131,-60,24,-20,0, 0,-11,0,.042f, 0,-16,0,
                1.75f, -10,141,-60,4,-26,0, -10,122,-60,40,-18,0, 0,-13,-9,.048f, 0,-18,-8,
                2.35f, -10,122,-60,40,-18,0, -10,141,-60,4,-26,0, 0,-13,9,.046f, 0,-17,8,
                2.85f, -6,104,-44,12,-10,0, -6,104,-44,12,-10,0, 0,-5,0,.012f, 0,-7,0,
                3.4f, 0,26,0,12,6,0, 0,26,0,12,6,0, 0,1,0,0, 0,2,0 }),
            new Clip("pack", true, true, false, 0f, 0f, 0f, 0f, 0.7f, new[] {
                0f, 26,8,24,96,10,0, 26,8,24,96,10,0, 0,2,0,0, 0,4,0,
                .32f, 36,7,33,131,22,0, 36,7,33,131,22,0, 0,7,0,-.022f, 0,8,0,
                .52f, 33,11,30,127,22,0, 33,11,30,127,22,0, 0,-4,0,.026f, 0,-3,0,
                .74f, 37,7,33,132,22,0, 37,7,33,132,22,0, 0,4,0,-.010f, 0,3,0,
                1.15f, 35,8,33,129,20,0, 35,8,33,129,20,0, 5,0,0,.002f, 6,-2,0,
                1.7f, 16,9,18,60,8,0, 16,9,18,60,8,0, 0,0,0,0, 0,0,0 }),
            new Clip("look", false, false, true, 0f, 0f, 0f, 0.35f, 0f, new[] {
                0f, 0,0,0,0,0,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0,
                .55f, 0,0,0,0,0,0, 0,0,0,0,0,0, -9,0,1,0, -40,-3,2,
                1.5f, 0,0,0,0,0,0, 0,0,0,0,0,0, -10,0,1,0, -44,-7,3,
                2.15f, 0,0,0,0,0,0, 0,0,0,0,0,0, 9,0,-1,0, 34,-2,-2,
                3.0f, 0,0,0,0,0,0, 0,0,0,0,0,0, 11,0,-1,0, 42,-9,-3,
                3.7f, 0,0,0,0,0,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0 }),
            new Clip("nod", false, false, false, 0.45f, 0f, 0f, 0.3f, 0f, new[] {
                0f, 0,0,0,0,0,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0,
                .18f, 0,0,0,0,0,0, 0,0,0,0,0,0, 0,2,0,0, 0,19,0,
                .36f, 0,0,0,0,0,0, 0,0,0,0,0,0, 0,0,0,0, 0,-5,0,
                .54f, 0,0,0,0,0,0, 0,0,0,0,0,0, 0,1,0,0, 0,13,0,
                .9f, 0,0,0,0,0,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0 }),
            new Clip("shake", false, false, false, 0f, 0f, 0f, 0f, 0f, new[] {
                0f, 0,0,0,0,0,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0,
                .17f, 0,0,0,0,0,0, 0,0,0,0,0,0, -2,0,0,0, -20,3,0,
                .39f, 0,0,0,0,0,0, 0,0,0,0,0,0, 2,0,0,0, 21,3,0,
                .61f, 0,0,0,0,0,0, 0,0,0,0,0,0, -2,0,0,0, -17,3,0,
                .82f, 0,0,0,0,0,0, 0,0,0,0,0,0, 1,0,0,0, 10,2,0,
                1.1f, 0,0,0,0,0,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0 }),
            new Clip("point", true, false, false, 0.2f, 0f, 0.1f, 0.4f, 0f, new[] {
                0f, 34,14,16,84,0,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0,
                .30f, 93,9,2,1,-8,4, 0,0,0,0,0,0, -9,2,0,0, 0,-2,0,
                .44f, 87,9,2,8,-4,2, 0,0,0,0,0,0, -8,2,0,0, 0,-2,0,
                1.35f, 88,10,2,6,-4,2, 0,0,0,0,0,0, -8,2,0,0, 0,-3,0,
                1.85f, 26,10,12,46,4,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0 }),
            new Clip("shrug", true, true, false, 0.2f, 0f, 0f, 0.9f, 1.4f, new[] {
                0f, 10,10,0,34,4,0, 10,10,0,34,4,0, 0,0,0,0, 0,0,0,
                .26f, 20,21,-50,82,-26,0, 20,21,-50,82,-26,0, 0,-2,0,.004f, 0,-2,9,
                .80f, 19,20,-48,78,-24,0, 19,20,-48,78,-24,0, 0,-2,0,.003f, 0,-2,10,
                1.3f, 8,10,0,26,4,0, 8,10,0,26,4,0, 0,0,0,0, 0,0,0 }),
            new Clip("think", true, true, true, 0f, 0f, 0f, 0.6f, 0f, new[] {
                0f, 34,6,34,96,8,0, 20,2,40,70,8,0, 0,2,0,0, 0,4,0,
                .45f, 70,4,40,120,16,0, 27,-3,66,97,4,0, -4,5,1,0, 12,6,-8,
                1.5f, 70,4,40,120,20,0, 27,-3,66,96,4,0, -5,5,1,0, 16,-9,-8,
                2.4f, 70,4,40,120,16,0, 27,-3,66,97,4,0, -3,4,0,0, -6,2,5,
                3.0f, 22,6,22,64,8,0, 14,6,26,48,8,0, 0,0,0,0, 0,0,0 }) { Touch = new Vector3(0.030f, -0.040f, 0.165f), In = 0.12f, Out = 0.45f },
            new Clip("clap", true, true, false, 0.9f, 0f, 0.3f, 0.5f, 0f, new[] {
                0f, 40,15,22,80,0,0, 40,15,22,80,0,0, 0,2,0,0, 0,-2,0,
                .18f, 47,1,44,71,-10,0, 47,1,44,71,-10,0, 0,2,0,.004f, 0,-3,2,
                .34f, 45,16,24,78,0,0, 45,16,24,78,0,0, 0,1,0,0, 0,-3,1,
                .50f, 47,1,44,71,-10,0, 47,1,44,71,-10,0, 0,2,0,.004f, 0,-3,-2,
                .66f, 45,16,24,78,0,0, 45,16,24,78,0,0, 0,1,0,0, 0,-3,-1,
                .82f, 47,1,44,71,-10,0, 47,1,44,71,-10,0, 0,2,0,.004f, 0,-3,2,
                .98f, 45,16,24,78,0,0, 45,16,24,78,0,0, 0,1,0,0, 0,-3,1,
                1.14f, 47,1,44,71,-10,0, 47,1,44,71,-10,0, 0,2,0,.004f, 0,-3,0,
                1.6f, 18,10,16,44,4,0, 18,10,16,44,4,0, 0,0,0,0, 0,0,0 }),
            new Clip("bow", true, true, true, 0.4f, 0.8f, 0f, 0f, 0f, new[] {
                0f, 2,7,12,14,6,0, 2,7,12,14,6,0, 0,0,0,0, 0,0,0,
                .45f, 13,5,18,17,6,0, 13,5,18,17,6,0, 0,33,0,-.010f, 0,30,0,
                .85f, 13,5,18,17,6,0, 13,5,18,17,6,0, 0,34,0,-.010f, 0,32,0,
                1.45f, 2,7,12,14,6,0, 2,7,12,14,6,0, 0,0,0,0, 0,0,0 }),
            new Clip("scratch", true, false, true, 0f, 0.1f, 0f, 0.3f, 0.6f, new[] {
                0f, 40,50,-30,90,0,0, 0,0,0,0,0,0, 0,0,0,0, 0,3,-4,
                .40f, 10,140,-80,70,14,0, 0,0,0,0,0,0, 2,3,4,0, 8,10,-14,
                .70f, 10,140,-80,70,14,0, 0,0,0,0,0,0, 2,3,4,0, 9,11,-15,
                1.25f, 10,140,-80,70,14,0, 0,0,0,0,0,0, 2,2,3,0, 7,8,-11,
                1.8f, 16,22,0,40,6,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0 }) { Touch = new Vector3(0.150f, 0.215f, -0.095f), In = 0.15f, Out = 0.45f, Rub = 0.022f },
            new Clip("yawn", true, false, true, 0f, 0.9f, 0.95f, 0.6f, 0.5f, new[] {
                0f, 30,8,30,86,6,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0,
                .50f, 80,20,40,118,24,0, 0,0,0,0,0,0, 0,-5,0,.004f, 0,-8,-3,
                1.35f, 84,20,40,116,26,0, 0,0,0,0,0,0, 0,-9,0,.010f, 0,-15,-5,
                1.80f, 66,14,40,112,18,0, 0,0,0,0,0,0, 0,0,0,0, 0,2,0,
                2.3f, 14,8,14,36,6,0, 0,0,0,0,0,0, 0,2,0,0, 0,3,0 }) { Touch = new Vector3(0.015f, 0.070f, 0.235f), In = 0.18f, Out = 0.65f },
            new Clip("doze", false, false, true, 0.2f, 1f, 0f, 0f, 0f, new[] {
                0f, 0,0,0,0,0,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0,
                1.2f, 0,0,0,0,0,0, 0,0,0,0,0,0, 0,0,0,0, 0,3,5,
                5.5f, 0,0,0,0,0,0, 0,0,0,0,0,0, 0,0,0,0, 0,3,6,
                6.0f, 0,0,0,0,0,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0 }),
            new Clip("laugh", true, true, false, 1f, 0.55f, 0.75f, 0.5f, 0.6f, new[] {
                0f, 10,12,30,60,6,0, 10,12,30,60,6,0, 0,0,0,0, 0,-4,0,
                .20f, 3,17,58,88,8,0, 1,20,58,90,8,0, 0,12,0,-.014f, 0,0,4,
                .36f, 0,19,58,86,8,0, -2,22,58,88,8,0, 0,3,0,.002f, 0,-14,4,
                .54f, 3,17,58,88,8,0, 1,20,58,90,8,0, 3,13,0,-.016f, 0,1,3,
                .70f, 0,19,58,86,8,0, -2,22,58,88,8,0, 3,3,0,.002f, 0,-14,-3,
                .88f, 3,17,58,88,8,0, 1,20,58,90,8,0, 0,12,0,-.014f, 0,0,-4,
                1.06f, 0,18,54,84,8,0, -2,20,54,86,8,0, 0,3,0,0, 0,-9,-3,
                1.6f, 6,10,18,36,6,0, 6,10,18,36,6,0, 0,0,0,0, 0,0,0 }),
            new Clip("throw", true, true, false, 0.3f, 0f, 0f, 0.2f, 0f, new[] {
                0f, 0,20,6,60,4,0, 14,16,8,40,6,0, 0,1,0,0, 0,2,0,
                .13f, -34,52,-28,82,-10,-6, 34,30,10,46,4,0, 25,-1,-5,-.012f, -6,2,4,
                .26f, -47,66,-52,88,-26,-10, 48,34,12,40,2,0, 43,-3,-9,-.034f, -10,2,7,
                .36f, 30,62,-28,22,16,8, 8,36,4,58,4,0, -12,9,-13,-.030f, 0,4,8,
                .47f, 70,34,28,18,28,6, -26,30,0,60,6,0, -34,15,-6,-.022f, 4,2,3,
                .64f, 62,8,44,46,16,0, -20,24,4,50,6,0, -29,11,-1,-.010f, 4,0,0,
                .92f, 14,9,16,26,8,0, 4,10,10,20,6,0, 0,0,0,0, 0,0,0 }),
            new Clip("talk_a", true, false, false, 0.2f, 0f, 0f, 0.4f, 0f, new[] {
                0f, 14,9,16,44,2,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0,
                .28f, 27,13,2,79,-20,0, 0,0,0,0,0,0, -3,2,0,0, -3,3,-2,
                .52f, 31,15,-6,68,-24,0, 0,0,0,0,0,0, -4,2,0,0, -3,-2,-3,
                .80f, 26,12,8,82,-14,0, 0,0,0,0,0,0, -2,1,0,0, 2,4,0,
                1.05f, 30,16,-8,70,-24,0, 0,0,0,0,0,0, -3,2,0,0, 0,-1,-2,
                1.5f, 12,9,14,38,2,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0 }),
            new Clip("talk_b", true, true, false, 0.3f, 0f, 0f, 0.6f, 0.25f, new[] {
                0f, 14,9,10,44,2,0, 14,9,10,44,2,0, 0,0,0,0, 0,0,0,
                .30f, 27,17,-14,74,-22,0, 25,16,-14,76,-22,0, 0,2,0,.002f, 0,-3,3,
                .62f, 24,10,14,86,-8,0, 24,10,14,86,-8,0, 0,3,0,0, 0,5,0,
                .92f, 30,20,-22,66,-26,0, 28,19,-22,68,-26,0, 2,1,0,.002f, 3,-3,-3,
                1.6f, 12,9,10,36,4,0, 12,9,10,36,4,0, 0,0,0,0, 0,0,0 }),
            new Clip("talk_c", false, true, false, 0.2f, 0f, 0f, 0.3f, 0f, new[] {
                0f, 0,0,0,0,0,0, 14,9,14,44,2,0, 0,0,0,0, 0,0,0,
                .26f, 0,0,0,0,0,0, 34,12,18,96,4,0, 4,2,0,0, 4,2,2,
                .46f, 0,0,0,0,0,0, 26,14,4,70,-14,0, 3,3,0,0, 3,6,1,
                .72f, 0,0,0,0,0,0, 34,12,18,94,4,0, 4,1,0,0, 5,-2,3,
                1.3f, 0,0,0,0,0,0, 10,9,14,34,4,0, 0,0,0,0, 0,0,0 }),
            // what the weather does to people
            new Clip("rain", true, false, true, 0.3f, 0f, 0f, 0.6f, 0f, new[] {
                0f, 22,14,0,60,4,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0,
                .55f, 50,20,-22,50,-8,0, 0,0,0,0,0,0, 3,-3,0,0, 6,-15,-3,
                1.4f, 53,21,-24,47,-10,0, 0,0,0,0,0,0, 3,-3,0,0, 9,-17,-4,
                2.1f, 49,19,-20,53,-8,0, 0,0,0,0,0,0, 5,3,0,0, 15,17,3,
                3.0f, 51,20,-22,51,-9,0, 0,0,0,0,0,0, 5,3,0,0, 14,14,2,
                3.8f, 14,10,8,34,4,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0 }) { PalmUp = 78f },
            new Clip("rub", true, true, true, 0.1f, 0.15f, 0.1f, 0.3f, 0.7f, new[] {
                0f, 24,8,22,80,4,0, 24,8,22,80,4,0, 0,2,0,0, 0,2,0,
                .40f, 34,6,34,100,4,0, 34,6,34,100,4,0, 0,6,0,-.006f, 0,9,0,
                1.6f, 34,6,34,100,4,0, 34,6,34,100,4,0, 2,7,0,-.008f, 3,12,2,
                2.6f, 34,6,34,102,4,0, 34,6,34,102,4,0, -2,6,0,-.006f, -4,9,-2,
                3.4f, 14,9,14,40,4,0, 14,9,14,40,4,0, 0,0,0,0, 0,0,0 }) { Meet = new Vector3(0.030f, 0.065f, 0.225f), Meets = true, In = 0.10f, Out = 0.55f, Rub = 0.026f, Elbow = new Vector3(0.25f, -0.95f, -0.20f) },
            new Clip("shiver", true, true, true, 0f, 0.25f, 0.1f, 0.2f, 1.3f, new[] {
                0f, 24,6,24,84,4,0, 24,6,24,84,4,0, 0,2,0,0, 0,3,0,
                .45f, 36,4,40,104,6,0, 36,4,40,104,6,0, 0,9,0,-.014f, 0,11,0,
                1.5f, 36,4,40,104,6,0, 36,4,40,104,6,0, 3,10,1,-.016f, -5,13,2,
                2.5f, 36,4,40,104,6,0, 36,4,40,104,6,0, -3,9,-1,-.014f, 6,10,-2,
                3.3f, 12,8,12,36,4,0, 12,8,12,36,4,0, 0,0,0,0, 0,0,0 }) { Meet = new Vector3(-0.100f, 0.075f, 0.165f), Meets = true, In = 0.12f, Out = 0.60f, Shake = 0.9f, Rate = 47f, Elbow = new Vector3(0.75f, -0.65f, 0.30f) },
            new Clip("shade", true, false, true, 0f, 0.35f, 0f, 0.1f, 0.5f, new[] {
                0f, 30,20,0,84,4,0, 0,0,0,0,0,0, 0,0,0,0, 0,2,0,
                .50f, 74,44,-10,112,0,0, 0,0,0,0,0,0, 0,2,0,0, 0,0,0,
                1.7f, 74,44,-10,112,0,0, 0,0,0,0,0,0, 7,3,0,.002f, 13,-2,1,
                3.1f, 74,44,-10,112,0,0, 0,0,0,0,0,0, -6,3,0,.002f, -12,-1,-1,
                4.2f, 14,10,8,36,4,0, 0,0,0,0,0,0, 0,0,0,0, 0,0,0 }) { Touch = new Vector3(0.055f, 0.225f, 0.205f), In = 0.15f, Out = 0.60f, PalmUp = 57f, Elbow = new Vector3(1f, 0.05f, 0.35f) },
            new Clip("dry", true, true, true, 0.3f, 0.95f, 0f, 0f, 0.4f, new[] {
                0f, 6,12,6,22,4,0, 6,12,6,22,4,0, 0,0,0,0, 0,2,0,
                .25f, 14,30,-6,38,4,0, 14,30,-6,38,4,0, 0,11,0,-.020f, 0,12,0,
                .95f, 14,32,-6,36,4,0, 14,32,-6,36,4,0, 0,10,0,-.018f, 0,9,0,
                1.45f, 4,9,8,16,4,0, 4,9,8,16,4,0, 0,0,0,0, 0,0,0 }) { Shake = 10f, Rate = 25f }
        };

        /// <summary>Let the body fidget by itself (look about, stretch, shift the backpack) when nothing happens for a while.</summary>
        public bool IdleActs = true;
        int m_Gesture = -1;
        bool m_OwnIdea; // nobody asked for the running gesture
        float m_GestureTime, m_IdleTime, m_NextAct = 7f, m_NextWord, m_ClipSmile, m_ClipEyes, m_ClipMouth, m_ClipBrow;
        readonly float[] m_GestureArm = new float[2]; // how much of each arm a gesture has taken
        readonly float[] m_Key = new float[Columns];

        /// <summary>Play a short movement on top of everything else. Returns false for an unknown name.</summary>
        public bool Gesture(string name)
        {
            for (int i = 0; i < s_Clips.Length; i++)
                if (s_Clips[i].Name == name) { StartGesture(i); return true; }
            return false;
        }

        public void StopGesture()
        {
            if (m_Gesture < 0) return;
            m_Gesture = -1;
            if (m_StartFade) return; // a change of state melts it away already
            m_StartFade = true;
            m_FadeFeet = false;
            m_FadeHalf = 0.06f;
        }

        /// <summary>Seconds a gesture takes, 0 for an unknown name.</summary>
        public static float GestureLength(string name)
        {
            foreach (Clip c in s_Clips) if (c.Name == name) return c.Length;
            return 0f;
        }

        void StartGesture(int i)
        {
            if (m_Gesture >= 0) { m_StartFade = true; m_FadeFeet = false; m_FadeHalf = 0.06f; } // melt out of the running one
            m_Gesture = i;
            m_ClipFist = s_Clips[i].Name switch
            {
                "cheer" or "pack" => 0.95f, // fists in the air, thumbs under the straps
                "throw" => 0.8f,
                "stretch" or "think" or "scratch" => 0.45f,
                "wave" or "clap" or "shade" or "shrug" or "point" or "rain" => -0.45f,
                "bow" or "laugh" or "shiver" => 0.2f,
                _ => -0.12f
            };
            m_OwnIdea = false;
            m_GestureTime = 0f;
            m_IdleTime = 0f;
        }

        void ApplyGesture(float dt)
        {
            ChooseGesture(dt);
            m_GestureArm[0] = m_GestureArm[1] = 0f;
            m_ClipSmile = m_ClipEyes = m_ClipMouth = m_ClipBrow = 0f;
            if (m_Gesture < 0) return;
            Clip clip = s_Clips[m_Gesture];
            m_GestureTime += dt;
            if (m_ClipFist > 0.75f && m_GestureTime > ThrowRelease - 0.03f && clip.Name == "throw") m_ClipFist = -0.4f; // lets go
            bool busy = State == HumanMotion.Glide || State == HumanMotion.Swim || State == HumanMotion.Tow || State == HumanMotion.Push || State == HumanMotion.Pull;
            if (busy || clip.Still && m_Striding && m_PoseSpeed > 0.5f) { StopGesture(); return; }
            if (m_GestureTime >= clip.Length) { m_Gesture = -1; return; }

            Sample(clip.Keys, m_GestureTime);
            float t = m_GestureTime, on = RigMath.Smooth(0f, 0.15f, t) * RigMath.Smooth(clip.Length, clip.Length - 0.30f, t);
            for (int s = 0; s < 2; s++)
            {
                if (s == 1 ? !clip.Right : !clip.Left) continue;
                int c = s == 1 ? 1 : 7;
                var arm = new Arm(m_Key[c], m_Key[c + 1], m_Key[c + 2], m_Key[c + 3], m_Key[c + 4], m_Key[c + 5]);
                m_Arm[s] = Arm.Mix(m_Arm[s], arm, on);
                m_ShoulderUp[s] += clip.Shrug * 9f * on;
                m_PoseHandGoal[s] *= 1f - on; // hands leave the knees to help with the story
                m_PalmUp[s] = clip.PalmUp * on;
                m_GestureArm[s] = on;
            }
            if (clip.Meets)
            {
                float rub = clip.Rub * Mathf.Sin(t * 17f), there = RigMath.Smooth(clip.In, clip.In + 0.2f, t) * RigMath.Smooth(clip.Length - clip.Out + 0.2f, clip.Length - clip.Out, t);
                for (int s = 0; s < 2; s++)
                {
                    float d = Side(s);
                    m_PoseHand[s] = m_P[Chest] + m_T[Chest] * (new Vector3(d * clip.Meet.x, clip.Meet.y + d * (rub * 0.4f + 0.008f), clip.Meet.z + d * rub) * m_K);
                    m_PoseHandGoal[s] = Mathf.Max(m_PoseHandGoal[s], there);
                    m_Elbow[s] = new Vector3(d * clip.Elbow.x, clip.Elbow.y, clip.Elbow.z);
                }
            }
            else if (clip.Out > 0f)
            {
                Vector3 at = clip.Touch + Vector3.up * (clip.Rub * Mathf.Sin(t * 21f));
                m_PoseHand[1] = m_P[Head] + m_T[Head] * (at * m_K);
                m_PoseHandGoal[1] = Mathf.Max(m_PoseHandGoal[1], RigMath.Smooth(clip.In, clip.In + 0.16f, t) * RigMath.Smooth(clip.Length - clip.Out + 0.16f, clip.Length - clip.Out, t));
                m_Elbow[1] = clip.Elbow;
            }
            if (clip.Shake > 0f)
            {
                float shake = clip.Shake * Mathf.Sin(t * clip.Rate) * on;
                m_ChestYaw += shake;
                m_HeadYaw += shake * 2.4f;
            }
            m_ChestYaw += m_Key[13] * on;
            m_HipYaw += m_Key[13] * 0.35f * on * (OnFeet(State) ? 1f : 0f);
            m_ChestPitch += m_Key[14] * on;
            m_ChestRoll += m_Key[15] * on;
            m_HeadYaw += m_Key[17] * on;
            m_HeadPitch += m_Key[18] * on;
            m_HeadRoll += m_Key[19] * on;
            if (OnFeet(State) && !m_Striding)
            {
                float rise = m_Key[16] * on;
                m_HipShift.y += rise * m_K;
                for (int s = 0; s < 2; s++) m_HeelUp[s] = Mathf.Max(m_HeelUp[s], rise * 640f); // on tiptoe
            }
            m_ClipSmile = clip.Smile * on;
            m_ClipEyes = clip.Eyes * on * RigMath.Smooth(0.15f, 0.4f, t) * RigMath.Smooth(clip.Length - 0.25f, clip.Length - 0.5f, t);
            m_ClipMouth = clip.Mouth * on * RigMath.Smooth(0.1f, 0.4f, t) * RigMath.Smooth(clip.Length - 0.2f, clip.Length - 0.6f, t);
            m_ClipBrow = clip.Brow * on;
        }

        void ChooseGesture(float dt)
        {
            bool free = m_Reach[0].Goal <= 0f && m_Reach[1].Goal <= 0f && m_Reach[0].Handle == null && m_Reach[1].Handle == null;
            if (m_TalkGoal > 0.05f)
            {
                m_IdleTime = 0f;
                m_NextWord -= dt;
                if (m_Gesture < 0 && m_NextWord <= 0f && free && Detail > 0)
                {
                    float r = Chance();
                    Gesture(r < 0.34f ? "talk_a" : r < 0.66f ? "talk_b" : r < 0.88f ? "talk_c" : "nod");
                    m_NextWord = Mathf.Lerp(1.2f, 3.2f, Chance()) + s_Clips[m_Gesture].Length;
                }
                return;
            }
            // a job for the hands, a seat, a jump or a film comes first
            if (m_Gesture >= 0 && m_OwnIdea && Suggest != null && !(IdleActs && free && Grounded && Holding <= 0f && Plain(State))) StopGesture();
            bool idle = IdleActs && free && Detail > 1 && Grounded && Holding <= 0f && !m_Striding && m_LookEased < 0.6f && (State <= HumanMotion.Run || State == HumanMotion.Talk);
            if (!idle || m_Gesture >= 0) { m_IdleTime = 0f; return; }
            m_IdleTime += dt * Mathf.Max(Style.life, 0.1f) * Restless;
            if (m_IdleTime < m_NextAct) return;
            float pick = Chance();
            string own = Suggest?.Invoke();
            if (own == null || !Gesture(own)) Gesture(pick < 0.36f ? "look" : pick < 0.60f && m_Bone[Pack] != null ? "pack" : pick < 0.80f ? "stretch" : pick < 0.92f ? "scratch" : "yawn");
            m_OwnIdea = true;
            m_NextAct = Mathf.Lerp(7f, 15f, Chance());
        }

        /// <summary>One smooth curve through the keys, in time.</summary>
        void Sample(float[] keys, float t)
        {
            int rows = keys.Length / Columns, i = 1;
            while (i < rows - 1 && keys[i * Columns] < t) i++;
            int a = (i - 1) * Columns, b = i * Columns, z = Math.Max(a - Columns, 0), n = Math.Min(b + Columns, (rows - 1) * Columns);
            float h = keys[b] - keys[a], u = Mathf.Clamp01((t - keys[a]) / h), u2 = u * u, u3 = u2 * u;
            float ka = h / Mathf.Max(keys[b] - keys[z], 1e-3f), kb = h / Mathf.Max(keys[n] - keys[a], 1e-3f);
            float pa = 2f * u3 - 3f * u2 + 1f, ma = (u3 - 2f * u2 + u) * ka, pb = 3f * u2 - 2f * u3, mb = (u3 - u2) * kb;
            for (int c = 1; c < Columns; c++) m_Key[c] = keys[a + c] * pa + (keys[b + c] - keys[z + c]) * ma + keys[b + c] * pb + (keys[n + c] - keys[a + c]) * mb;
        }
    }
}
