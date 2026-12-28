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
    public static class CursorImage
    {
        public const int Size = 32;
        const int SourceSize = Size * 2;

        public static byte[] Load(string resources)
        {
            const int length = SourceSize * SourceSize * 4;
            byte[] source;
            try
            {
                string path = NativeFiles.Under(NativeFiles.Local(resources), "Cursor.bytes");
                if (!File.Exists(path)) return null;
                using var reader = new BinaryReader(File.OpenRead(path));
                if (reader.BaseStream.Length != length) return null;
                source = reader.ReadBytes(length);
                if (source.Length != length) return null;
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                return null;
            }

            // Both images are bottom-up RGBA. Ignore the RGB hidden behind transparent edges.
            var pixels = new byte[Size * Size * 4];
            bool visible = false;
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int first = 8 * (y * SourceSize + x);
                int dst = 4 * (y * Size + x);
                int alpha = 0;
                int red = 0, green = 0, blue = 0;
                for (int i = 0; i < 4; i++)
                {
                    int p = first + 4 * ((i / 2) * SourceSize + i % 2);
                    int a = source[p + 3];
                    alpha += a;
                    red += source[p] * a;
                    green += source[p + 1] * a;
                    blue += source[p + 2] * a;
                }
                if (alpha == 0) continue;
                pixels[dst] = (byte)((red + alpha / 2) / alpha);
                pixels[dst + 1] = (byte)((green + alpha / 2) / alpha);
                pixels[dst + 2] = (byte)((blue + alpha / 2) / alpha);
                pixels[dst + 3] = (byte)((alpha + 2) / 4);
                visible |= pixels[dst + 3] != 0;
            }
            return visible ? pixels : null;
        }
    }
}
