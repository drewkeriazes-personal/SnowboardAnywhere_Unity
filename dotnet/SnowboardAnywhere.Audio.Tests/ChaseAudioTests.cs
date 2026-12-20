using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SnowboardAnywhere.Game.Audio.Chase;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.Audio.Tests
{
    /// <summary>
    /// The chase sounds beyond the recorded script: the sim's events to their sounds (TS GameAudio.outrunEvent), the
    /// panner against the WebAudio spec's formulas, and what the mix renders.
    /// </summary>
    public class ChaseAudioTests
    {
        const int SR = 48000;

        sealed class Music : IChaseMusic
        {
            public readonly List<string> calls = new List<string>();
            public void Stage(double gain, double lowpass) => calls.Add($"stage {gain} {lowpass}");
            public void ScratchStop() => calls.Add("scratch");
            public void Resume() => calls.Add("resume");
        }

        static (ChaseAudio chase, Music music) Make()
        {
            var music = new Music();
            return (new ChaseAudio(SR, new Rng(5).next, music) { Log = new List<object[]>() }, music);
        }

        static List<string> Heard(ChaseAudio c, OutrunEventKind kind, MonsterState m = null)
        {
            c.Log.Clear();
            c.Hear(new OutrunEvent { kind = kind, m = m });
            return c.Log.Select(e => e[0] is "roar" ? $"roar {e[1]}" : e[0] is "tone" ? $"tone {e[2]}" : (string)e[0]).ToList();
        }

        [Test]
        public void EachEventPlaysItsSounds()
        {
            var (c, music) = Make();
            Assert.That(Heard(c, OutrunEventKind.wake), Is.EqualTo(new[] { "roar wake", "burst", "burst" }));
            Assert.That(Heard(c, OutrunEventKind.spawn, new MonsterState { id = 1 }), Is.Empty,
                "the first monster wakes with its own roar");
            Assert.That(Heard(c, OutrunEventKind.spawn, new MonsterState { id = 2 }), Is.EqualTo(new[] { "roar spawn", "burst", "burst" }));
            Assert.That(Heard(c, OutrunEventKind.roar), Is.EqualTo(new[] { "roar spawn", "burst", "burst" }));
            Assert.That(Heard(c, OutrunEventKind.sight), Is.EqualTo(new[] { "roar sight", "burst", "burst" }));
            Assert.That(Heard(c, OutrunEventKind.closecall), Is.EqualTo(new[] { "roar angry", "burst", "burst", "tone 600", "tone 900" }));
            Assert.That(Heard(c, OutrunEventKind.footfall, new MonsterState { dist = 50 }), Is.EqualTo(new[] { "burst", "tone 48" }));
            Assert.That(Heard(c, OutrunEventKind.footfall), Is.Empty, "a footfall with no monster");
            Assert.That(Heard(c, OutrunEventKind.second), Is.Empty);
            Assert.That(Heard(c, OutrunEventKind.boost), Is.Empty, "the boost key plays the whoosh itself");
            Assert.That(music.calls, Is.Empty);

            c.Update(1 / 30.0, 40, true, false); // in close: the music down and the drums on
            Assert.That(c.Mix.DrumsPlaying, Is.True);
            music.calls.Clear();
            Assert.That(Heard(c, OutrunEventKind.caught), Is.Empty, "caught with no monster");
            Assert.That(Heard(c, OutrunEventKind.caught, new MonsterState()), Is.EqualTo(new[] { "drumsStop" }));
            Assert.That(music.calls, Is.EqualTo(new[] { "scratch" }), "the record scratch, and the music stays stopped");
            c.Update(1 / 30.0, 5, false, false); // the caught frames: no chase, and no stage call undoes the scratch
            Assert.That(music.calls, Is.EqualTo(new[] { "scratch" }));

            c.Update(1 / 30.0, 40, true, false);
            music.calls.Clear();
            Assert.That(Heard(c, OutrunEventKind.escaped), Is.EqualTo(new[]
            {
                "roar giveup", "burst", "burst", "drumsStop", "tone 660", "tone 880", "tone 1100", "tone 1320",
            }));
            Assert.That(music.calls.Last(), Is.EqualTo("resume"));
        }

        [Test]
        public void StopKeepsTheScratchAndEndResumes()
        {
            var (c, music) = Make();
            c.Update(1 / 30.0, 100, true, true);
            Assert.That(c.Layers[2], Is.GreaterThan(0), "the drone is up");
            Assert.That(c.Layers[4], Is.GreaterThan(0), "the boost wind is up");
            c.Stop();
            Assert.That(new[] { c.Layers[0], c.Layers[2], c.Layers[4] }, Is.All.EqualTo(0));
            Assert.That(music.calls.Last(), Is.Not.EqualTo("resume"));
            c.End();
            Assert.That(music.calls.Last(), Is.EqualTo("resume"));
            // a NaN distance is no monster, as TS's Number.isFinite
            music.calls.Clear();
            c.Update(1 / 30.0, double.NaN, true, false);
            Assert.That(music.calls, Is.Empty);
        }

        [Test]
        public void ThePannerIsTheSpecs()
        {
            var at = new V3(100, 200, 50);
            var north = new V3(0, 1, 0);
            var up = new V3(0, 0, 1);
            // facing north: east is right, west is left, ahead and behind are centred
            Assert.That(ChasePanner.Azimuth(new V3(10, 0, 0), north, up), Is.EqualTo(90).Within(1e-9));
            Assert.That(ChasePanner.Azimuth(new V3(-10, 0, 0), north, up), Is.EqualTo(-90).Within(1e-9));
            Assert.That(ChasePanner.Azimuth(new V3(0, 10, 0), north, up), Is.EqualTo(0).Within(1e-9));
            Assert.That(Math.Abs(ChasePanner.Azimuth(new V3(0, -10, 0), north, up)), Is.EqualTo(180).Within(1e-9));
            Assert.That(ChasePanner.Azimuth(new V3(0, 0, 10), north, up), Is.EqualTo(0), "straight above");
            var (l, r) = ChasePanner.Gains(at, north, up, at);
            Assert.That((l, r), Is.EqualTo((Math.Sqrt(0.5), Math.Sqrt(0.5))).Within(1e-12), "at the listener: centred, full gain");
            (l, r) = ChasePanner.Gains(at, north, up, new V3(100, 190, 50));
            Assert.That(l, Is.EqualTo(r).Within(1e-12), "behind plays centred (equal power folds it to the front)");
            (l, r) = ChasePanner.Gains(at, north, up, new V3(90, 200, 50));
            Assert.That((l, r), Is.EqualTo((1.0, 0.0)).Within(1e-12), "10 m to the left: the left ear only, inside the 20 m ref");
            // the inverse model: 20 / (20 + 1.5 (d - 20)) past 20 m
            Assert.That(ChasePanner.DistanceGain(5), Is.EqualTo(1));
            Assert.That(ChasePanner.DistanceGain(100), Is.EqualTo(20 / (20 + 1.5 * 80)).Within(1e-15));
            // 45 degrees right at 100 m: x = 0.75 of the way
            (l, r) = ChasePanner.Gains(at, north, up, new V3(100 + 100 / Math.Sqrt(2), 200 + 100 / Math.Sqrt(2), 50));
            double g = 20 / (20 + 1.5 * 80);
            Assert.That((l, r), Is.EqualTo((Math.Cos(0.75 * Math.PI / 2) * g, Math.Sin(0.75 * Math.PI / 2) * g)).Within(1e-12));
        }

        static (double left, double right) Rms(float[] d)
        {
            double l = 0, r = 0;
            for (int i = 0; i < d.Length; i += 2) { l += d[i] * d[i]; r += d[i + 1] * d[i + 1]; }
            return (Math.Sqrt(l / (d.Length / 2)), Math.Sqrt(r / (d.Length / 2)));
        }

        [Test]
        public void TheMonsterIsHeardWhereItIs()
        {
            var (c, _) = Make();
            c.SetListener((0, 0, 10), (0, 1, 0), (0, 0, 1));
            c.SetMonster(new MonsterState { x = -30, y = 0, z = 8.5 }); // 30 m to the left, at ear height
            c.Mix.Render(new float[SR / 5 * 2], 2); // the positions glide in
            c.Roar(Roar.Angry);
            var buf = new float[SR / 2 * 2];
            c.Mix.Render(buf, 2);
            var (l, r) = Rms(buf);
            Assert.That(l, Is.GreaterThan(0.01), "the roar is heard");
            Assert.That(r, Is.LessThan(l * 0.05), "from the left");
            Assert.That(buf.All(x => !float.IsNaN(x) && !float.IsInfinity(x)));
            // the effects go to both ears alike
            c.CountBeep(true);
            buf = new float[SR / 4 * 2];
            c.Mix.Render(buf, 2);
            (l, r) = Rms(buf);
            Assert.That(r, Is.GreaterThan(0.01));
            // the war drums play from the stage that brings them in, on both ears
            for (int i = 0; i < 60; i++) c.Update(1 / 30.0, 50, true, false);
            Assert.That(c.Mix.DrumsPlaying, Is.True);
            buf = new float[SR * 2];
            c.Mix.Render(buf, 2);
            (l, r) = Rms(buf);
            Assert.That(r, Is.GreaterThan(0.01), "the drums and the drone");
            // one channel gets both ears' sum
            var mono = new float[1024];
            c.Mix.Render(mono, 1);
            Assert.That(mono.Any(x => x != 0));
        }
    }
}
