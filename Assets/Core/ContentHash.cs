// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;

namespace LumaDeck
{
    public static class ContentHash
    {
        public static byte[] Compute(Stream input, byte[] buffer, CancellationToken cancel, Action<int> read = null)
        {
            if (buffer == null || buffer.Length == 0) throw new ArgumentException(nameof(buffer));
            cancel.ThrowIfCancellationRequested();
            using var native = Sha256Handle.Open();
            using var sha = native == null ? SHA256.Create() : null;
            int n;
            while ((n = input.Read(buffer, 0, buffer.Length)) != 0)
            {
                cancel.ThrowIfCancellationRequested();
                if (native != null) native.Append(buffer, n);
                else sha.TransformBlock(buffer, 0, n, buffer, 0);
                read?.Invoke(n);
            }
            sha?.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
            return native?.Finish() ?? sha.Hash;
        }

        internal static byte[] Compute(byte[] bytes)
        {
            using var native = Sha256Handle.Open();
            if (native != null)
            {
                native.Append(bytes, bytes.Length);
                return native.Finish();
            }
            using var sha = SHA256.Create();
            return sha.ComputeHash(bytes);
        }

        // Windows 10+ exposes BCRYPT_SHA256_ALG_HANDLE in bcrypt.h. Keep Mono's SHA256
        // when that provider isn't available. A failed update must never validate a file.
        sealed class Sha256Handle : Microsoft.Win32.SafeHandles.SafeHandleZeroOrMinusOneIsInvalid
        {
            public Sha256Handle() : base(true) { }

            [DllImport("bcrypt.dll")]
            static extern int BCryptCreateHash(IntPtr algorithm, out Sha256Handle hash, IntPtr state, uint stateBytes,
                IntPtr key, uint keyBytes, uint flags);
            [DllImport("bcrypt.dll")]
            static extern int BCryptHashData(Sha256Handle hash, [In] byte[] buffer, uint length, uint flags);
            [DllImport("bcrypt.dll")]
            static extern int BCryptFinishHash(Sha256Handle hash, [Out] byte[] digest, uint length, uint flags);
            [DllImport("bcrypt.dll")]
            static extern int BCryptDestroyHash(IntPtr hash);

            protected override bool ReleaseHandle() => BCryptDestroyHash(handle) == 0;

            public static Sha256Handle Open()
            {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
                try
                {
                    var sha256 = new IntPtr(0x41);
                    if (BCryptCreateHash(sha256, out var hash, IntPtr.Zero, 0, IntPtr.Zero, 0, 0) == 0) return hash;
                    hash?.Dispose();
                }
                catch (DllNotFoundException) { return null; }
                catch (EntryPointNotFoundException) { return null; }
#endif
                return null;
            }

            public void Append(byte[] buffer, int length)
            {
                if (BCryptHashData(this, buffer, (uint)length, 0) != 0) throw new IOException("无法计算资源摘要");
            }

            public byte[] Finish()
            {
                var digest = new byte[32];
                if (BCryptFinishHash(this, digest, (uint)digest.Length, 0) != 0) throw new IOException("无法读取资源摘要");
                return digest;
            }
        }
    }
}
