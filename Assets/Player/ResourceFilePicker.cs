// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.IO;
using System.Runtime.InteropServices;

namespace LumaDeck
{
    internal static class ResourceFilePicker
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        sealed class FileDialog
        {
            internal int Size;
            internal IntPtr Owner, Instance;
            internal IntPtr Filter;
            internal IntPtr CustomFilter;
            internal int CustomLength, FilterIndex = 1;
            internal IntPtr File;
            internal int Capacity = 32768;
            internal IntPtr FileTitle;
            internal int TitleLength;
            internal IntPtr InitialDirectory;
            internal string Title;
            // Explorer style, existing file and path only, preserve cwd, omit Recent Files.
            internal int Flags = 0x80000 | 0x1000 | 0x800 | 0x8 | 0x02000000;
            internal short FileOffset, ExtensionOffset;
            internal IntPtr DefaultExtension, CustomData, Hook, TemplateName, Reserved;
            internal int ReservedValue, FlagsEx;
        }

        [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern bool GetOpenFileNameW([In, Out] FileDialog dialog);
        [DllImport("comdlg32.dll")] static extern uint CommDlgExtendedError();
#endif

        internal static string Pick(string title, bool library = false)
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            var dialog = new FileDialog { Title = title, Owner = GetActiveWindow(), Size = Marshal.SizeOf(typeof(FileDialog)) };
            dialog.File = Marshal.AllocHGlobal(2 * dialog.Capacity);
            try
            {
                dialog.Filter = Marshal.StringToHGlobalUni(AppIdentity.Name + (library ? "\0library.json;scene.json\0\0" : "\0resources.json\0\0"));
                Marshal.WriteInt16(dialog.File, 0);
                if (GetOpenFileNameW(dialog)) return Marshal.PtrToStringUni(dialog.File);
                uint error = CommDlgExtendedError();
                if (error != 0) throw new IOException("GetOpenFileNameW 0x" + error.ToString("X"));
            }
            finally
            {
                Marshal.FreeHGlobal(dialog.Filter);
                Marshal.FreeHGlobal(dialog.File);
            }
#endif
            return null;
        }
    }
}
