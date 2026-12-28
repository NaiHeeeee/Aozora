// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.RegularExpressions;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Texture;
using Newtonsoft.Json.Linq;
using static LumaDeck.NativeFiles;

namespace LumaDeck.Tools;

internal sealed partial class Prepare
{
    readonly Dictionary<string, string> portraits = new(StringComparer.OrdinalIgnoreCase);

    // CharacterCollect uses a 404 x 456 canvas. The old lobby WebP and preview GIF are 304 x 240 and 192 x 192.
    internal static bool IsPortrait(string path)
    {
        using var input = File.OpenRead(path);
        Span<byte> header = stackalloc byte[24];
        return input.ReadAtLeast(header, header.Length, false) == header.Length &&
            header[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) && header[12..16].SequenceEqual("IHDR"u8) &&
            BinaryPrimitives.ReadInt32BigEndian(header[16..]) == 404 && BinaryPrimitives.ReadInt32BigEndian(header[20..]) == 456;
    }

    internal static IEnumerable<string> PortraitNames(JToken row)
    {
        string prefab = Text(row["prefab"], "prefab");
        if (prefab.StartsWith("Lobby", StringComparison.OrdinalIgnoreCase)) prefab = prefab[5..];
        if (prefab.EndsWith("_multi", StringComparison.OrdinalIgnoreCase)) prefab = prefab[..^6];
        foreach (string value in new[] { (string)row["dev"], prefab, (string)row["pathName"] })
        {
            if (string.IsNullOrEmpty(value) || !Regex.IsMatch(value, @"\A[A-Za-z0-9_-]+\z")) continue;
            string name = value.EndsWith("_default", StringComparison.OrdinalIgnoreCase) ? value[..^8] : value;
            yield return "Student_Portrait_" + name + "_Collection";
        }
    }

    void ReadPortraits(string windows)
    {
        if (windows == "-") return;
        var needed = rows.Where(r => (bool?)r["conflict"] != true &&
            (!(bool)r["installed"] || (bool?)r["missingPortrait"] == true))
            .SelectMany(PortraitNames).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (needed.Count == 0) return;
        string directory = Local(windows);
        foreach (var path in Directory.EnumerateFiles(directory, "uis-01_common-14_charactercollect-*.bundle").Order())
        {
            var manager = new AssetsManager();
            try
            {
                var bundle = manager.LoadBundleFile(Under(directory, Path.GetFileName(path)), true);
                var file = manager.LoadAssetsFileFromBundle(bundle, 0, false);
                foreach (var info in file.file.GetAssetsOfType(AssetClassID.Texture2D))
                {
                    var texture = TextureFile.ReadTextureFile(manager.GetBaseField(file, info));
                    string name = texture.m_Name;
                    if (!needed.Contains(name)) continue;
                    Require(!portraits.ContainsKey(name), "多个资源包提供同名头像 " + name);
                    Require(texture.m_Width == 404 && texture.m_Height == 456 &&
                        (texture.m_StreamData.size == 0 || texture.m_StreamData.path == $"archive:/{file.name}/{file.name}.resS"),
                        "头像尺寸或数据来源不符 " + name);
                    byte[] pixels = texture.DecodeTextureRaw(texture.FillPictureData(file), useBgra: true);
                    Require(pixels?.Length == 404 * 456 * 4, "头像解码失败 " + name);
                    string png = Under(root, "portraits/" + name + ".png");
                    Require(ConvertPortrait(png, pixels, null), "头像写入失败 " + name);
                    portraits.Add(name, png);
                }
            }
            finally { manager.UnloadAll(); }
        }
    }

    static bool ConvertPortrait(string output, byte[] pixels, string webp)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(output));
        var start = new ProcessStartInfo("ffmpeg") { UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = pixels != null };
        foreach (string arg in new[] { "-nostdin", "-v", "error", "-n" }) start.ArgumentList.Add(arg);
        string[] input = pixels != null
            ? new[] { "-f", "rawvideo", "-pixel_format", "bgra", "-video_size", "404x456", "-i", "pipe:0", "-vf", "vflip" }
            : new[] { "-protocol_whitelist", "file", "-f", "webp_pipe", "-i", webp };
        foreach (string arg in input.Append("-frames:v").Append("1").Append(output)) start.ArgumentList.Add(arg);
        using var process = Process.Start(start);
        if (pixels != null)
        {
            using var stream = process.StandardInput.BaseStream;
            stream.Write(pixels);
        }
        process.WaitForExit();
        return process.ExitCode == 0 && IsPortrait(output);
    }

    string Portrait(JToken row, JObject report)
    {
        string id = Number(row["id"]?.ToString(), "id").ToString();
        string student = Number(row["character"]?.ToString(), "character").ToString();
        string name = PortraitNames(row).FirstOrDefault(portraits.ContainsKey);
        string output;
        if (name != null) output = portraits[name];
        else
        {
            string webp = pictures == null ? null : Under(pictures, student + ".webp");
            if (!File.Exists(webp)) { report["missingPortrait"] = new JArray(PortraitNames(row).Distinct()); return null; }
            output = Under(root, "portraits/" + id + ".png");
            if (!ConvertPortrait(output, null, webp)) { report["invalidPortrait"] = Path.GetFileName(webp); return null; }
            name = Path.GetFileName(webp);
        }
        report["portrait"] = name;
        return Include(output, "cover-" + id, "image");
    }
}
