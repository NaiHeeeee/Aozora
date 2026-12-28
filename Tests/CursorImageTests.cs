// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.IO;
using LumaDeck;
using static NativeFixture;

internal static class CursorImageTests
{
    public static void Run()
    {
        using var fixture = new NativeFixture();
        string path = Path.Combine(fixture.Root, "Cursor.bytes");
        byte[] Load() => CursorImage.Load(fixture.Root);
        Check(Load() == null, "missing pointer");
        foreach (int n in new[] { 16383, 16384, 16385 })
        {
            File.WriteAllBytes(path, new byte[n]);
            Check(Load() == null, "incorrect size or transparent pointer");
        }

        var source = new byte[64 * 64 * 4];
        void Set(int x, int y, byte r, byte g, byte b, byte a) =>
            new byte[] { r, g, b, a }.CopyTo(source, (y * 64 + x) * 4);
        Set(0, 0, 10, 30, 50, 255);
        Set(1, 0, 90, 50, 10, 85);
        Set(0, 1, 255, 255, 255, 0);
        Set(1, 1, 255, 100, 255, 0);
        Set(63, 63, 9, 8, 7, 254);
        File.WriteAllBytes(path, source);
        var expected = new byte[32 * 32 * 4];
        new byte[] { 30, 35, 40, 85 }.CopyTo(expected, 0);
        new byte[] { 9, 8, 7, 64 }.CopyTo(expected, expected.Length - 4);
        Check(expected.AsSpan().SequenceEqual(Load()), "cursor orientation, weighted edges and rounding");
        using var held = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Check(Load() == null, "locked pointer");
        Console.WriteLine("Cursor image: local RGBA, weighted edges and fallback passed.");
    }
}
