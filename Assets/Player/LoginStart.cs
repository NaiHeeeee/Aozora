// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;

namespace LumaDeck
{
    internal enum LoginMode { Off, Registry, Task }

    internal static class LoginStart
    {
        enum Operation { Check, Create, Remove }
        const string Name = "AozoraDesktop";
        static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

        internal static void Change(LoginMode previous, LoginMode next, string exe)
        {
            if ((uint)previous > (uint)LoginMode.Task || (uint)next > (uint)LoginMode.Task)
                throw new ArgumentOutOfRangeException();
            if (previous == next) return;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            var path = new StringBuilder(32768);
            uint length = GetModuleFileNameW(IntPtr.Zero, path, path.Capacity);
            if (length == 0 || length >= path.Capacity || IntPtr.Size != 8 ||
                Environment.GetCommandLineArgs().Contains("--check") || !Path.IsPathRooted(exe) ||
                !string.Equals(Path.GetFullPath(exe), path.ToString(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException();
            string entry = InstallLayout.Entry(path.ToString());
            if ((File.GetAttributes(entry) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new InvalidOperationException();
            using var backend = new Windows(entry, previous == LoginMode.Task || next == LoginMode.Task);
            Switch(previous, next, backend.Item);
#else
            throw new PlatformNotSupportedException();
#endif
        }

        // Create returns true only when this call created the entry. Never roll back a pre-existing one.
        static void Switch(LoginMode previous, LoginMode next, Func<LoginMode, Operation, bool> item)
        {
            if (previous == next) return;
            bool remove = previous != LoginMode.Off && item(previous, Operation.Check);
            bool added = next != LoginMode.Off && item(next, Operation.Create);
            try
            {
                if (added && !item(next, Operation.Check)) throw new InvalidOperationException();
                if (remove) item(previous, Operation.Remove);
            }
            catch (Exception failure)
            {
                if (added)
                {
                    try { item(next, Operation.Remove); }
                    catch (Exception undo) { throw new AggregateException(failure, undo); }
                }
                throw;
            }
        }

        static string Command(string exe)
        {
            if (exe.Length < 4 || exe[1] != ':' || exe[2] != '\\' || exe.Contains('%') ||
                exe.Contains('"') || !exe.EndsWith(@"\Aozora.exe", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException();
            return "\"" + exe + "\"";
        }

        static string Definition(string exe, string sid)
        {
            return new XElement(Ns + "Task", new XAttribute("version", "1.2"),
                new XElement(Ns + "RegistrationInfo", new XElement(Ns + "Author", Name)),
                new XElement(Ns + "Triggers", new XElement(Ns + "LogonTrigger", new XElement(Ns + "UserId", sid))),
                new XElement(Ns + "Principals", new XElement(Ns + "Principal", new XAttribute("id", Name),
                    new XElement(Ns + "UserId", sid), new XElement(Ns + "LogonType", "InteractiveToken"),
                    new XElement(Ns + "RunLevel", "LeastPrivilege"))),
                new XElement(Ns + "Settings", new XElement(Ns + "DisallowStartIfOnBatteries", false),
                    new XElement(Ns + "StopIfGoingOnBatteries", false), new XElement(Ns + "ExecutionTimeLimit", "PT0S")),
                new XElement(Ns + "Actions", new XAttribute("Context", Name),
                    new XElement(Ns + "Exec", new XElement(Ns + "Command", exe)))).ToString();
        }

        // Task Scheduler may expand defaults. Check the effective identity, trigger and exact action.
        static bool OwnedTask(string xml, string exe, string sid)
        {
            var root = XElement.Parse(xml);
            XElement One(string container, string name)
            {
                var element = root.Elements(Ns + container).SingleOrDefault()?.Elements().SingleOrDefault();
                return element?.Name == Ns + name ? element : null;
            }
            var trigger = One("Triggers", "LogonTrigger");
            var principal = One("Principals", "Principal");
            var action = One("Actions", "Exec");
            var settings = root.Element(Ns + "Settings");
            return root.Name == Ns + "Task" && root.Element(Ns + "RegistrationInfo")?.Element(Ns + "Author")?.Value == Name &&
                trigger?.Element(Ns + "UserId")?.Value == sid &&
                trigger.Elements().All(e => e.Name == Ns + "UserId" || e.Name == Ns + "Enabled" && e.Value == "true") &&
                (string)principal?.Attribute("id") == Name && principal.Element(Ns + "UserId")?.Value == sid &&
                principal.Element(Ns + "LogonType")?.Value == "InteractiveToken" &&
                ((string)principal.Element(Ns + "RunLevel") ?? "LeastPrivilege") == "LeastPrivilege" &&
                (string)action?.Parent?.Attribute("Context") == Name && action.Elements().SingleOrDefault()?.Name == Ns + "Command" &&
                action.Element(Ns + "Command")?.Value == exe && settings?.Element(Ns + "ExecutionTimeLimit")?.Value == "PT0S" &&
                settings.Element(Ns + "DisallowStartIfOnBatteries")?.Value == "false" &&
                settings.Element(Ns + "StopIfGoingOnBatteries")?.Value == "false" &&
                ((string)settings.Element(Ns + "Enabled") ?? "true") == "true" &&
                ((string)settings.Element(Ns + "Hidden") ?? "false") == "false";
        }

        static void RequireOwner(bool ours)
        {
            if (!ours) throw new InvalidOperationException("Login entry is not owned by Aozora.");
        }

#if !LUMA_PORTABLE
        internal static bool SelfTest() => RunSelfTest(checkWindows: true);
        internal static bool SelfTestInMemory() => RunSelfTest(checkWindows: false);

        static bool RunSelfTest(bool checkWindows)
        {
            const string exe = @"C:\本地 软件 & Docs\Aozora.exe", sid = "S-1-5-21-1-2-3-1001";
            string packed = Path.Combine(Path.GetDirectoryName(exe), "Resources", "Runtime", AppIdentity.FileName);
            if (InstallLayout.Entry(packed) != exe || InstallLayout.Entry(exe) != exe ||
                InstallLayout.Resources(Path.GetDirectoryName(packed)) != Path.GetDirectoryName(Path.GetDirectoryName(packed)))
                return false;
            var command = Command(exe);
            var xml = Definition(exe, sid);
            if (command != "\"C:\\本地 软件 & Docs\\Aozora.exe\"" || !OwnedTask(xml, exe, sid) ||
                OwnedTask(xml, exe, sid + "0") || OwnedTask(xml, exe + " extra", sid) ||
                OwnedTask(xml.Replace("LeastPrivilege", "HighestAvailable"), exe, sid)) return false;

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (checkWindows)
            {
                using var service = new Windows(exe, true);
                if (!service.TestDefinition()) return false;
            }
#endif
            var records = new string[3];
            bool failRemove = false, failVerify = false;
            bool Item(LoginMode mode, Operation operation)
            {
                ref string value = ref records[(int)mode];
                bool exists = value != null;
                if (exists) RequireOwner(mode == LoginMode.Task ? OwnedTask(value, exe, sid) : value == command);
                if (operation == Operation.Check) return exists && !failVerify;
                if (operation == Operation.Create)
                {
                    if (!exists) value = mode == LoginMode.Task ? xml : command;
                    return !exists;
                }
                if (failRemove && mode == LoginMode.Registry) throw new InvalidOperationException();
                value = null;
                return exists;
            }
            bool Fails(LoginMode from, LoginMode to)
            {
                try { Switch(from, to, Item); return false; }
                catch (InvalidOperationException) { return true; }
            }

            Switch(LoginMode.Off, LoginMode.Registry, Item);
            failRemove = true;
            if (!Fails(LoginMode.Registry, LoginMode.Task) || records[1] != command || records[2] != null) return false;
            records[2] = xml;
            if (!Fails(LoginMode.Registry, LoginMode.Task) || records[2] != xml) return false;
            failRemove = false;
            records[2] = xml.Replace("</Command>", "</Command><Arguments>extra</Arguments>");
            if (!Fails(LoginMode.Registry, LoginMode.Task) || records[1] != command || records[2] == null) return false;
            records[2] = null;
            Switch(LoginMode.Registry, LoginMode.Task, Item);
            if (records[1] != null || records[2] != xml) return false;
            Switch(LoginMode.Task, LoginMode.Off, Item);
            failVerify = true;
            if (records[2] != null || !Fails(LoginMode.Off, LoginMode.Registry) || records[1] != null) return false;
            records[1] = command + " extra";
            return Fails(LoginMode.Registry, LoginMode.Off) && Fails(LoginMode.Off, LoginMode.Registry) &&
                records[1] == command + " extra";
        }

#endif
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern uint GetModuleFileNameW(IntPtr module, StringBuilder path, int length);

        sealed class Windows : IDisposable
        {
            const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
            readonly string exe, command, sid, taskName;
            IntPtr folder;
            bool initialized;

            internal Windows(string exe, bool tasks)
            {
                this.exe = exe;
                command = Command(exe);
                if (!tasks) return;
                sid = CurrentSid();
                taskName = Name + "-" + sid;
            }

            internal bool Item(LoginMode mode, Operation operation)
                => mode == LoginMode.Registry ? Registry(operation) : Task(operation);

            static void Check(int error)
            {
                if (error != 0) throw new System.ComponentModel.Win32Exception(error);
            }

            bool Registry(Operation operation)
            {
                bool add = operation == Operation.Create;
                if (add && command.Length > 260) throw new PathTooLongException();
                var user = new IntPtr(unchecked((int)0x80000001)); // HKEY_CURRENT_USER
                IntPtr key;
                int error = add
                    ? RegCreateKeyExW(user, Run, 0, null, 0, 3, IntPtr.Zero, out key, out _)
                    : RegOpenKeyExW(user, Run, 0, operation == Operation.Check ? 1 : 3, out key);
                if (!add && error == 2) return false;
                Check(error);
                try
                {
                    var expected = Encoding.Unicode.GetBytes(command + "\0");
                    int size = expected.Length;
                    var value = new byte[size];
                    error = RegQueryValueExW(key, Name, IntPtr.Zero, out int type, value, ref size);
                    if (error == 2)
                    {
                        if (add) Check(RegSetValueExW(key, Name, 0, 1, expected, expected.Length));
                        return add;
                    }
                    Check(error);
                    RequireOwner(type == 1 && size == expected.Length && value.SequenceEqual(expected));
                    if (operation == Operation.Remove) Check(RegDeleteValueW(key, Name));
                    return !add;
                }
                finally { RegCloseKey(key); }
            }

            static string CurrentSid()
            {
                if (!OpenProcessToken(GetCurrentProcess(), 8, out var token))
                    throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                var info = Marshal.AllocHGlobal(256);
                try
                {
                    if (!GetTokenInformation(token, 1, info, 256, out _) ||
                        !ConvertSidToStringSidW(Marshal.ReadIntPtr(info), out var text))
                        throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                    try { return Marshal.PtrToStringUni(text); }
                    finally { LocalFree(text); }
                }
                finally { Marshal.FreeHGlobal(info); CloseHandle(token); }
            }

            // Windows SDK taskschd.h, x64 IDispatch vtables. No automation binder or shell.
            [StructLayout(LayoutKind.Explicit, Size = 24)]
            struct EmptyVariant { [FieldOffset(0)] public long type; }
            delegate int Connect(IntPtr self, EmptyVariant server, EmptyVariant user, EmptyVariant domain, EmptyVariant password);
            delegate int Lookup(IntPtr self, [MarshalAs(UnmanagedType.BStr)] string name, out IntPtr entry);
            delegate int Register(IntPtr self, [MarshalAs(UnmanagedType.BStr)] string name,
                [MarshalAs(UnmanagedType.BStr)] string xml, int flags, EmptyVariant user, EmptyVariant password,
                int login, EmptyVariant security, out IntPtr entry);
            delegate int Delete(IntPtr self, [MarshalAs(UnmanagedType.BStr)] string name, int flags);
            delegate int Xml(IntPtr self, [MarshalAs(UnmanagedType.BStr)] out string xml);

            static T Method<T>(IntPtr instance, int slot) where T : Delegate =>
                Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size));

#if !LUMA_PORTABLE
            delegate int NewTask(IntPtr self, uint flags, out IntPtr definition);
            delegate int WriteXml(IntPtr self, [MarshalAs(UnmanagedType.BStr)] string xml);

            // Exercise the same COM marshaller on a detached definition. Never connect or register.
            internal bool TestDefinition()
            {
                var service = NewService();
                try
                {
                    Marshal.ThrowExceptionForHR(Method<NewTask>(service, 9)(service, 0, out var definition));
                    try
                    {
                        Marshal.ThrowExceptionForHR(Method<WriteXml>(definition, 20)(definition, Definition(exe, sid)));
                        Marshal.ThrowExceptionForHR(Method<Xml>(definition, 19)(definition, out var xml));
                        return OwnedTask(xml, exe, sid);
                    }
                    finally { Marshal.Release(definition); }
                }
                finally { Marshal.Release(service); }
            }

#endif
            IntPtr NewService()
            {
                int result = CoInitializeEx(IntPtr.Zero, 0);
                if (result != unchecked((int)0x80010106)) // RPC_E_CHANGED_MODE means the thread already has an apartment.
                {
                    Marshal.ThrowExceptionForHR(result);
                    initialized = true;
                }
                Guid scheduler = new("0f87369f-a4e5-4cfc-bd3e-73e6154572dd"), serviceId = new("2faba4c7-4da9-4013-9697-20cc3fd40f85");
                Marshal.ThrowExceptionForHR(CoCreateInstance(ref scheduler, IntPtr.Zero, 1, ref serviceId, out var service));
                return service;
            }

            void OpenFolder()
            {
                var service = NewService();
                try
                {
                    Marshal.ThrowExceptionForHR(Method<Connect>(service, 10)(service, default, default, default, default));
                    Marshal.ThrowExceptionForHR(Method<Lookup>(service, 7)(service, @"\", out folder));
                }
                finally { Marshal.Release(service); }
            }

            bool Task(Operation operation)
            {
                if (folder == IntPtr.Zero) OpenFolder();
                int result = Method<Lookup>(folder, 13)(folder, taskName, out var task);
                if (result == unchecked((int)0x80070002))
                {
                    if (operation != Operation.Create) return false;
                    // TASK_CREATE only, TASK_LOGON_INTERACTIVE_TOKEN. The principal and trigger both name this SID.
                    Marshal.ThrowExceptionForHR(Method<Register>(folder, 16)(folder, taskName, Definition(exe, sid),
                        2, default, default, 3, default, out task));
                    Marshal.Release(task);
                    return true;
                }
                Marshal.ThrowExceptionForHR(result);
                try
                {
                    Marshal.ThrowExceptionForHR(Method<Xml>(task, 20)(task, out var xml));
                    RequireOwner(OwnedTask(xml, exe, sid));
                    if (operation == Operation.Remove)
                        Marshal.ThrowExceptionForHR(Method<Delete>(folder, 15)(folder, taskName, 0));
                    return operation != Operation.Create;
                }
                finally { Marshal.Release(task); }
            }

            public void Dispose()
            {
                if (folder != IntPtr.Zero) Marshal.Release(folder);
                if (initialized) CoUninitialize();
            }

            [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegCreateKeyExW(IntPtr key,
                string sub, int reserved, string type, int options, int access, IntPtr security, out IntPtr opened, out int created);
            [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegOpenKeyExW(IntPtr key,
                string sub, int options, int access, out IntPtr opened);
            [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegQueryValueExW(IntPtr key,
                string name, IntPtr reserved, out int type, [Out] byte[] data, ref int size);
            [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegSetValueExW(IntPtr key,
                string name, int reserved, int type, byte[] data, int size);
            [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern int RegDeleteValueW(IntPtr key, string name);
            [DllImport("advapi32.dll")] static extern int RegCloseKey(IntPtr key);
            [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr process, int access, out IntPtr token);
            [DllImport("advapi32.dll", SetLastError = true)] static extern bool GetTokenInformation(IntPtr token, int kind,
                IntPtr info, int size, out int length);
            [DllImport("advapi32.dll", SetLastError = true)] static extern bool ConvertSidToStringSidW(IntPtr sid, out IntPtr text);
            [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
            [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
            [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr memory);
            [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved, int flags);
            [DllImport("ole32.dll")] static extern void CoUninitialize();
            [DllImport("ole32.dll")] static extern int CoCreateInstance(ref Guid cls, IntPtr outer, int context,
                ref Guid iid, out IntPtr instance);
        }
#endif
    }
}
