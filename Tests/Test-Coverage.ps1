#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param([Parameter(Mandatory)][string]$Source,
    [ValidatePattern("^[a-zA-Z0-9_-]+$")][string]$Name = (Get-Date -Format yyyyMMdd-HHmmss))
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$exe = Join-Path $root 'Build\PreferenceCheck\Aozora.exe'
$library = (Resolve-Path -LiteralPath $Source).Path
. "$PSScriptRoot\NativeFixture.ps1"
Assert-PreferencePlayer $exe
. "$PSScriptRoot\WindowCheck.ps1"

# The two external windows belong to this process. Only a fresh thread joins the player's private desktop.
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

public static class LumaCoverageWindows {
 [StructLayout(LayoutKind.Sequential)] struct Area { public int left,top,right,bottom; }
 [StructLayout(LayoutKind.Sequential)] struct Message {
   public IntPtr hwnd; public uint id; public IntPtr wParam,lParam; public uint time; public int x,y; public uint reserved;
 }
 [DllImport("user32", SetLastError=true)] static extern bool SetThreadDesktop(IntPtr desk);
 [DllImport("user32", SetLastError=true)] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
 [DllImport("user32", SetLastError=true)] static extern bool SystemParametersInfoW(uint action,uint param,out Area area,uint flags);
 [DllImport("user32", CharSet=CharSet.Unicode, SetLastError=true)]
 static extern IntPtr CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,int w,int h,
     IntPtr parent,IntPtr menu,IntPtr instance,IntPtr data);
 [DllImport("user32")] static extern bool ShowWindow(IntPtr hwnd,int command);
 [DllImport("user32")] static extern bool IsWindowVisible(IntPtr hwnd);
 [DllImport("user32", SetLastError=true)] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
 [DllImport("user32", SetLastError=true)] static extern bool GetWindowRect(IntPtr hwnd,out Area bounds);
 [DllImport("user32", SetLastError=true)] static extern bool DestroyWindow(IntPtr hwnd);
 [DllImport("user32")] static extern bool PeekMessageW(out Message message,IntPtr hwnd,uint min,uint max,uint flags);
 [DllImport("user32")] static extern IntPtr DispatchMessageW(ref Message message);
 [DllImport("kernel32")] static extern uint WaitForSingleObject(IntPtr handle,uint ms);

 public static void Run(IntPtr desk,IntPtr player,string folder) {
   Exception failure=null;
   var thread=new Thread(() => {
     try { Probe(desk,player,folder); }
     catch(Exception e) { failure=e; }
   }) { IsBackground=true };
   thread.Start();
   thread.Join();
   if(failure!=null) throw new InvalidOperationException("Coverage fixture failed: "+failure.Message,failure);
 }

 static void Probe(IntPtr desk,IntPtr player,string folder) {
   if(!SetThreadDesktop(desk)) throw new Win32Exception();
   if(SetThreadDpiAwarenessContext(new IntPtr(-4))==IntPtr.Zero) throw new Win32Exception();
   if(!SystemParametersInfoW(0x30,0,out var area,0)) throw new Win32Exception(); // SPI_GETWORKAREA
   int mid=area.left+(area.right-area.left)/2;
   if(area.right-area.left<4 || area.bottom<=area.top) throw new Exception("Invalid primary work area");
   IntPtr left=IntPtr.Zero, right=IntPtr.Zero;
   void Place(ref IntPtr hwnd,int x,int end) {
     if(hwnd==IntPtr.Zero) {
       hwnd=CreateWindowExW(0,"STATIC","Coverage fixture",0x80000004,x,area.top,end-x,area.bottom-area.top,
           IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero); // WS_POPUP | SS_BLACKRECT
       if(hwnd==IntPtr.Zero) throw new Win32Exception();
       ShowWindow(hwnd,8); // SW_SHOWNA
     } else if(!SetWindowPos(hwnd,IntPtr.Zero,x,area.top,end-x,area.bottom-area.top,0x14)) throw new Win32Exception();
     if(!GetWindowRect(hwnd,out var rect)) throw new Win32Exception();
     if(rect.left!=x || rect.right!=end || rect.top!=area.top || rect.bottom!=area.bottom)
       throw new Exception("Fixture bounds differ from the requested physical pixels");
   }
   void Step(string phase,bool showLeft=false,bool showRight=false) {
     if(IsWindowVisible(left)!=showLeft || IsWindowVisible(right)!=showRight)
       throw new Exception("Unexpected window visibility at "+phase);
     string file=Path.Combine(folder,"coverage-"+phase);
     File.WriteAllText(file+".ready","");
     var watch=Stopwatch.StartNew();
     while(!File.Exists(file+".ack")) {
       if(watch.Elapsed.TotalSeconds>25) throw new TimeoutException("Missing "+file+".ack");
       if(PeekMessageW(out var msg,IntPtr.Zero,0,0,1)) DispatchMessageW(ref msg);
       if(WaitForSingleObject(player,20)!=258 && !File.Exists(file+".ack"))
         throw new Exception("Player stopped during "+phase);
     }
   }
   try {
     Step("empty");
     Place(ref left,area.left,mid);
     Step("half",true);
     int quarter=(area.right-area.left)/4;
     Place(ref right,mid-quarter,area.right-quarter);
     Step("overlap",true,true);
     Place(ref right,mid+1,area.right);
     Step("gap",true,true);
     Place(ref right,mid,area.right);
     Step("full",true,true);
     ShowWindow(left,0);
     ShowWindow(right,0);
     Step("hidden");
   }
   finally {
     bool a=left==IntPtr.Zero || DestroyWindow(left);
     bool b=right==IntPtr.Zero || DestroyWindow(right);
     if(!a || !b) throw new Win32Exception();
   }
   left=right=IntPtr.Zero;
   Step("closed");
 }
}
'@

$dir = (New-Item -ItemType Directory -Path "$root\Build\Checks\$Name").FullName
$log = Join-Path $dir 'player.log'
$options = "-force-gfx-direct -force-d3d11 -screen-fullscreen 0 -screen-width 1280 -screen-height 720 --source ""$library"" --scene Home/10088 --check ""$dir"" --window-test yes --coverage-test yes -logFile ""$log"""
$player = [LumaTestWindow]::new($exe, $options)
try {
    [LumaCoverageWindows]::Run($player.PrivateDesktop, $player.PlayerHandle, $dir)
    $player.VerifyExit()
} catch {
    $player.Abort()
    throw
} finally { $player.Dispose() }

$phases = Select-String -LiteralPath $log -Pattern '^PROBE_COVERAGE phase=(\S+)' |
    ForEach-Object { $_.Matches[0].Groups[1].Value }
if (($phases -join ',') -cne 'empty,half,overlap,gap,full,hidden,closed') { throw "Unexpected coverage sequence: $log" }
if (!(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_COVER_SWITCH scene=Home/10089 ') -or
    !(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_COMPLETE failures=0$') -or
    (Select-String -LiteralPath $log -Quiet -Pattern '^(PROBE_FAIL|PROBE_COMPLETE failures=[1-9]|[A-Za-z.]+Exception:)')) {
    throw "Coverage probe failed: $log"
}
"OK - $log"
