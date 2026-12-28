// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System.Security.Cryptography;
using System.Runtime.Versioning;
using Newtonsoft.Json.Linq;

namespace LumaDeck.Tools;

internal static class Signing
{
    const string KeyName = "LumaDeck.Resources.v1";

    [SupportedOSPlatform("windows")]
    static CngKey Open(bool initialize)
    {
        if (CngKey.Exists(KeyName)) return CngKey.Open(KeyName);
        if (!initialize) throw new InvalidOperationException("当前用户没有发布密钥。先执行 init-key，并核对客户端公钥。");
        var settings = new CngKeyCreationParameters
        {
            KeyUsage = CngKeyUsages.Signing,
            ExportPolicy = CngExportPolicies.None
        };
        settings.Parameters.Add(new CngProperty("Length", BitConverter.GetBytes(3072), CngPropertyOptions.None));
        return CngKey.Create(CngAlgorithm.Rsa, KeyName, settings);
    }

    internal static RSA Publisher(bool initialize = false)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("签名密钥需要 Windows 用户密钥存储。");
        using var key = Open(initialize);
        return new RSACng(key);
    }

    internal static string Modulus(RSA key) => Convert.ToBase64String(key.ExportParameters(false).Modulus);
}
