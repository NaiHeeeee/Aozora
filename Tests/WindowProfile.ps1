# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

# Unity stores some elapsed times in eight bytes tagged as REG_DWORD. RegistryKey.SetValue
# narrows those to Int32. Preserve the original type and length in the isolated test product.
if (!('AozoraTestDuration' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
public static class AozoraTestDuration {
 [DllImport("advapi32.dll", CharSet=CharSet.Unicode, ExactSpelling=true)]
 static extern int RegSetValueExW(SafeRegistryHandle key, string name, int reserved, int type, byte[] data, int size);
 public static void Restore(RegistryKey key, string name, long value) {
    if (key.Name != @"HKEY_CURRENT_USER\Software\Aozora Desktop\Aozora-PreferenceCheck" ||
        !System.Text.RegularExpressions.Regex.IsMatch(name, @"^(Home/10088|Scenario/9000200001)/seconds(_h[0-9]+)?\z"))
        throw new InvalidOperationException("Unexpected test duration");
    int status = RegSetValueExW(key.Handle, name, 0, (int)RegistryValueKind.DWord, BitConverter.GetBytes(value), sizeof(long));
    if (status != 0) throw new System.ComponentModel.Win32Exception(status);
 }
}
"@
}
function Read-LumaWindowValues($Key, $Names) {
    $values = @{}
    if ($null -ne $Key) {
        foreach ($name in $Key.GetValueNames()) {
            if (($name -creplace '_h[0-9]+$', '') -cnotin $Names) { continue }
            $values[$name] = @{
                Kind = $Key.GetValueKind($name)
                Data = $Key.GetValue($name, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
            }
        }
    }
    return $values
}
function Restore-LumaWindowValues($Before, $Names) {
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Aozora Desktop\Aozora-PreferenceCheck', $true)
    if ($null -eq $key) {
        if ($Before.Count) { throw 'The isolated profile disappeared during the test.' }
        return
    }
    try {
        $after = Read-LumaWindowValues $key $Names
        foreach ($name in $after.Keys) {
            if (!$Before.ContainsKey($name)) { $key.DeleteValue($name) }
        }
        $equals = [Collections.StructuralComparisons]::StructuralEqualityComparer
        foreach ($name in $Before.Keys) {
            $saved = $Before[$name]
            if ($after[$name].Kind -ne $saved.Kind -or !$equals.Equals($after[$name].Data, $saved.Data)) {
                if ($saved.Kind -eq [Microsoft.Win32.RegistryValueKind]::DWord -and $saved.Data -is [long]) {
                    [AozoraTestDuration]::Restore($key, $name, $saved.Data)
                } else {
                    $key.SetValue($name, $saved.Data, $saved.Kind)
                }
            }
        }
        $actual = Read-LumaWindowValues $key $Names
        if ($actual.Count -ne $Before.Count) { throw 'Test preference count did not recover.' }
        foreach ($name in $Before.Keys) {
            if ($actual[$name].Kind -ne $Before[$name].Kind -or !$equals.Equals($actual[$name].Data, $Before[$name].Data)) {
                throw "Test preference did not recover: $name"
            }
        }
    } finally { $key.Dispose() }
}

function Save-LumaWindowValues($Names) {
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Aozora Desktop\Aozora-PreferenceCheck')
    try { Read-LumaWindowValues $key $Names } finally { if ($key) { $key.Dispose() } }
}
