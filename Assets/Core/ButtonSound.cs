// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.IO;

namespace LumaDeck
{
    public static class ButtonSound
    {
        public const int Rate = 44100;

        public static float[] Load(string resources, bool back, out bool local)
        {
            local = false;
            try
            {
                string path = NativeFiles.Under(NativeFiles.Local(resources), back ? "Sounds/Back.wav" : "Sounds/Press.wav");
                if (File.Exists(path))
                {
                    var samples = ReadWave(path);
                    if (samples != null)
                    {
                        local = true;
                        return samples;
                    }
                }
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException) { }

            var sound = new float[back ? 3136 : 1968];
            for (int i = 0; i < sound.Length; i++)
            {
                double t = (double)i / Rate;
                sound[i] = (float)(back ? Back(t) : Press(t));
            }
            return sound;
        }

        // Short, mono PCM only. A malformed custom cue must never interrupt startup.
        static float[] ReadWave(string path)
        {
            using var reader = new BinaryReader(File.OpenRead(path));
            var stream = reader.BaseStream;
            if (stream.Length < 46 || stream.Length > 65536 || reader.ReadUInt32() != 0x46464952 ||
                reader.ReadUInt32() != stream.Length - 8 || reader.ReadUInt32() != 0x45564157) return null;
            bool pcm = false;
            while (stream.Position + 8 <= stream.Length)
            {
                uint tag = reader.ReadUInt32(), size = reader.ReadUInt32();
                long next = stream.Position + size + (size & 1);
                if (next > stream.Length) return null;
                if (tag == 0x20746D66) // fmt
                {
                    if (size < 16 || reader.ReadUInt16() != 1 || reader.ReadUInt16() != 1 ||
                        reader.ReadUInt32() != Rate || reader.ReadUInt32() != Rate * 2 ||
                        reader.ReadUInt16() != 2 || reader.ReadUInt16() != 16) return null;
                    pcm = true;
                }
                else if (tag == 0x61746164 && pcm) // data
                {
                    if (size < 2 || size > Rate || (size & 1) != 0) return null;
                    var samples = new float[size / 2];
                    for (int i = 0; i < samples.Length; i++) samples[i] = reader.ReadInt16() / 32768f;
                    return samples;
                }
                stream.Position = next;
            }
            return null;
        }

        static double Pulse(double t, double spread) => Math.Exp(-.5 * t * t / (spread * spread));
        static double Sweep(double t, double hz, double slope, double phase) =>
            Math.Sin(phase + 2 * Math.PI * (hz + .5 * slope * t) * t);

        // A light double click followed by a brighter, shorter reflection.
        static double Press(double t)
        {
            double a = t - .00312, b = t - .03966;
            return .098 * Pulse(a, a < 0 ? .00138 : .00161) * Math.Min(1, t / .0011) *
                    (Sweep(a, 2540, 36700, .37) + .326 * Sweep(a, 610, 4400, .15) + .137 * Sweep(a, 1420, 15900, -1.3))
                + .098 * Pulse(b, b < 0 ? .00122 : .00112) *
                    (Sweep(b, 3140, -95000, 1) + .18 * Sweep(b, 1330, -62000, .13))
                + .048 * Pulse(b + .00103, .00088) *
                    (Sweep(b, 2510, 159000, .85) + .2 * Sweep(b, 8470, 142000, .87));
        }

        static double Back(double t)
        {
            double a = t - .02768;
            return .233 * Pulse(a, a < 0 ? .00695 : .00566) *
                    (Sweep(a, 551, -9620, 1.24) + .029 * Sweep(a, 1150, -5600, 1.45))
                + .019 * Pulse(a - .004, .00596) * Sweep(a, 1690, -29300, .15)
                + .009 * Pulse(a - .018, .0045) * Sweep(a, 635, -28700, .27)
                + .006 * Pulse(a - .029, .0023) * Sweep(a, 606, 1800, 1.22);
        }
    }
}
