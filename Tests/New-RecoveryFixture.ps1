#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Destination,
    [switch]$HoldShared
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\NativeFixture.ps1"
New-NativeFixture -Source $Source -Target $Destination -Phase Truncated -HoldShared:$HoldShared
