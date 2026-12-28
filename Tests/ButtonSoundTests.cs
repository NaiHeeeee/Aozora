// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.IO;
using System.Linq;
using LumaDeck;
using static NativeFixture;

internal static class ButtonSoundTests
{
    public static void Run()
    {
        using var fixture = new NativeFixture();
        string path = Path.Combine(Directory.CreateDirectory(Path.Combine(fixture.Root, "Sounds")).FullName, "Press.wav");
        float[] Read(bool back, bool expected)
        {
            var samples = ButtonSound.Load(fixture.Root, back, out bool local);
            Check(local == expected, "button sound source");
            return samples;
        }

        static double Level(float[] cue) => 10 * Math.Log10(cue.Average(x => x * x));
        var press = Read(false, false);
        var back = Read(true, false);
        Check(ButtonSound.Rate == 44100 && press.Length == 1968 && back.Length == 3136, "button timing");
        Check(press[..360].Max() > .08 && press[480..1400].All(x => Math.Abs(x) < .001) &&
            press[1600..].Max() > .08, "distinct press transients");
        Check(Math.Abs(Level(press) + 32.2) < .3 && Math.Abs(Level(back) + 23.7) < .3 &&
            back.All(x => Math.Abs(x) < .3), "button level and headroom");

        using (var wave = new BinaryWriter(File.Create(path)))
        {
            wave.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); wave.Write(52); wave.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); wave.Write(16);
            wave.Write((short)1); wave.Write((short)1); wave.Write(44100); wave.Write(88200);
            wave.Write((short)2); wave.Write((short)16);
            wave.Write(System.Text.Encoding.ASCII.GetBytes("JUNK")); wave.Write(1); wave.Write((short)0);
            wave.Write(System.Text.Encoding.ASCII.GetBytes("data")); wave.Write(6);
            wave.Write(short.MinValue); wave.Write((short)0); wave.Write((short)16384);
        }
        Check(Read(false, true).SequenceEqual(new[] { -1f, 0f, .5f }), "PCM samples, odd chunk padding");
        Check(Read(true, false).SequenceEqual(back), "independent cues");
        var data = File.ReadAllBytes(path);
        foreach (int offset in new[] { 0, 4, 8, 16, 20, 22, 24, 34, 40, 46, 50 })
        {
            var bad = (byte[])data.Clone();
            bad[offset] = 255;
            File.WriteAllBytes(path, bad);
            Check(Read(false, false).SequenceEqual(press), "reject malformed WAV at " + offset);
        }
        File.WriteAllBytes(path, data[..^1]);
        Check(Read(false, false).SequenceEqual(press), "reject truncated WAV");
        Console.WriteLine($"Button sounds: samples={press.Length}/{back.Length} levels={Level(press):F2}/{Level(back):F2} dBFS");
    }
}
