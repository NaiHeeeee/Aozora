# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

# ScreenCapture requires a rendering window. Keep that window off the user's desktop.
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.ComponentModel;
using System.Runtime.InteropServices;
public class LumaTestWindow : IDisposable {
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct Startup {
  public int size;
  public string reserved,desktop,title;
  public int x,y,w,h,cols,rows,attr,flags;
  public short show,count;
  public IntPtr reserved2,stdin,stdout,stderr;
 }
 [StructLayout(LayoutKind.Sequential)] struct Pi { public IntPtr process,thread; public uint pid,tid; }
 [DllImport("user32", CharSet=CharSet.Unicode, SetLastError=true)] static extern IntPtr CreateDesktopW(string name,IntPtr device,IntPtr mode,uint flags,uint access,IntPtr sa);
 [DllImport("user32")] static extern bool CloseDesktop(IntPtr desk);
 [DllImport("kernel32", CharSet=CharSet.Unicode, SetLastError=true)] static extern bool CreateProcessW(string exe,string command, IntPtr sa,IntPtr ta,bool inherit,uint flags,IntPtr env,string cwd,ref Startup si,out Pi pi);
 [DllImport("kernel32")] static extern uint WaitForSingleObject(IntPtr handle,uint ms);
 [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);
 [DllImport("kernel32")] static extern bool TerminateProcess(IntPtr handle,uint code);
 Pi proc; IntPtr desk;
 public LumaTestWindow(string exe,string args) {
   var name="DeckTest"+Guid.NewGuid().ToString("N");
   desk=CreateDesktopW(name,IntPtr.Zero,IntPtr.Zero,0,0x43,IntPtr.Zero);
   if(desk==IntPtr.Zero) throw new Win32Exception();
   var si=new Startup{size=Marshal.SizeOf<Startup>(),desktop=name};
   if(!CreateProcessW(exe,"\""+exe+"\" "+args,IntPtr.Zero,IntPtr.Zero,false,0,IntPtr.Zero,Path.GetDirectoryName(exe),ref si,out proc)) {
     var error=new Win32Exception(); CloseDesktop(desk); throw error;
   }
   CloseHandle(proc.thread);
 }
 [DllImport("kernel32")] static extern bool GetExitCodeProcess(IntPtr handle,out uint code);
 public IntPtr PrivateDesktop => desk;
 public IntPtr PlayerHandle => proc.process;
 public bool WaitForExit(uint timeout) {
   uint status=WaitForSingleObject(proc.process, timeout);
   if(status==0) return true;
   if(status==258) return false;
   throw new Win32Exception();
 }
 public void Abort() {
   if(WaitForSingleObject(proc.process,0)==258) {
     TerminateProcess(proc.process,1);
     WaitForSingleObject(proc.process,6000);
   }
 }
 public void VerifyExit(uint timeout = 105000) {
   if(WaitForSingleObject(proc.process,timeout)!=0) {
     TerminateProcess(proc.process,1);
     WaitForSingleObject(proc.process,6000);
     throw new TimeoutException();
   }
   if(!GetExitCodeProcess(proc.process,out uint code) || code!=0) throw new Exception("Player exit: "+code);
 }
 public void Dispose() {
   CloseHandle(proc.process);
   CloseDesktop(desk);
 }
}
'@
