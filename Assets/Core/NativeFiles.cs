// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Buffers;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LumaDeck
{
    internal static class NativeFiles
    {
        internal const int Format = 1;
        internal static readonly UTF8Encoding Utf8 = new(false, true);
        static readonly Regex Digest = new(@"\A[a-f0-9]{64}\z", RegexOptions.CultureInvariant);
        static readonly Regex Name = new(@"\A[a-z0-9][a-z0-9_-]{0,95}\z", RegexOptions.CultureInvariant);
        static readonly Regex Reserved = new(@"\A(con|prn|aux|nul|com[0-9]|lpt[0-9])(\.|\z)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidDataException(message);
        }

        internal static string Text(JToken token, string field)
        {
            if (token?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)token))
                throw new InvalidDataException("缺少字符串 " + field);
            return (string)token;
        }

        internal static string HashValue(JToken token, string field)
        {
            string value = Text(token, field);
            Require(Digest.IsMatch(value), "无效的 SHA-256 " + field);
            return value;
        }

        internal static long Number(JToken token, string field)
        {
            string s = Text(token, field);
            Require(long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out long n) &&
                n > 0 && n.ToString(CultureInfo.InvariantCulture) == s, "编号无效 " + field);
            return n;
        }

        internal static string Version(string name)
        {
            Require(name != null && Name.IsMatch(name) && !Reserved.IsMatch(name), "修订号无效 " + name);
            return name;
        }

        internal static string Local(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("请选择本地资源库目录。");
            path = path.Trim().Trim('"');
            if (Path.DirectorySeparatorChar == '\\' && (path.StartsWith(@"\\", StringComparison.Ordinal) ||
                path.StartsWith("//", StringComparison.Ordinal))) throw new InvalidDataException("请选择本地目录。");
            string full = Path.GetFullPath(path);
            string drive = Path.GetPathRoot(full);
            if (Path.DirectorySeparatorChar == '\\')
                Require(drive.Length == 3 && drive[1] == ':' && new DriveInfo(drive).DriveType != DriveType.Network,
                    "请选择本地目录。");
            string rest = full.Substring(drive.Length).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return rest.Length == 0 ? drive : Under(drive, rest.Replace(Path.DirectorySeparatorChar, '/'));
        }

        // Catalog paths use only forward slashes. Never follow a junction, symlink or alternate stream.
        internal static string Under(string parent, string relative)
        {
            foreach (string part in relative.Split('/'))
            {
                Require(part.Length != 0 && part != "." && part != ".." && !part.EndsWith(".", StringComparison.Ordinal)
                    && !part.EndsWith(" ", StringComparison.Ordinal) && part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
                    && part.IndexOf(':') < 0 && part.IndexOf('\\') < 0 && !Reserved.IsMatch(part), "非法路径 " + relative);
                parent = Path.Combine(parent, part);
                try
                {
                    Require((File.GetAttributes(parent) & FileAttributes.ReparsePoint) == 0, "不支持链接路径 " + parent);
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
            }
            return parent;
        }

        internal static string Hex(byte[] hash) => BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
        internal static string Hash(byte[] bytes) => Hex(ContentHash.Compute(bytes));

        internal static string Hash(Stream input, CancellationToken cancel = default, Action<int> read = null)
        {
            var buffer = ArrayPool<byte>.Shared.Rent(65536);
            try { return Hex(ContentHash.Compute(input, buffer, cancel, read)); }
            finally { ArrayPool<byte>.Shared.Return(buffer); }
        }

        internal static JObject Json(string path, string expected = null)
        {
            using var stream = File.OpenRead(path);
            Require(stream.Length > 0 && stream.Length <= 32 * 1024 * 1024, "清单大小无效 " + path);
            if (expected != null)
            {
                Require(Hash(stream) == expected, "SHA-256 不匹配 " + path);
                stream.Position = 0;
            }
            return ReadJson(stream, path);
        }

        internal static JObject ReadJson(Stream stream, string path)
        {
            using var text = new StreamReader(stream, Utf8, false);
            using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None, MaxDepth = 96 };
            try
            {
                var result = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                Require(!reader.Read(), "清单尾部有多余内容 " + path);
                return result;
            }
            catch (JsonException e) { throw new InvalidDataException("清单格式错误 " + path, e); }
        }

        internal static string ObjectName(string kind, string sha)
        {
            Require(Digest.IsMatch(sha), "无效的对象摘要");
            return kind switch
            {
                "audio" => $"objects/audio/{sha.Substring(0, 2)}/{sha}.ogg",
                "bundle" => $"objects/bundles/{sha.Substring(0, 2)}/{sha}.bundle",
                "image" => $"objects/images/{sha.Substring(0, 2)}/{sha}.png",
                _ => throw new InvalidDataException("资源类型无效 " + kind)
            };
        }
    }
}
