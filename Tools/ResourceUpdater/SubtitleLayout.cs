// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using Newtonsoft.Json.Linq;
using static LumaDeck.NativeFiles;

namespace LumaDeck.Tools;

internal sealed partial class Prepare
{
    void Layout()
    {
        var scripts = new Dictionary<string,JObject>();
        foreach (var region in new[]{"jp","gl","cn"})
        {
            string path = Under(cache,region+"-scripts.json");
            if (!File.Exists(path)) continue;
            var data = Json(path);
            scripts[region] = (JObject)data["scripts"];
            sources[region+"-scripts"] = new JObject { ["state"] = "ok", ["sha256"] = Hash(File.ReadAllBytes(path)),
                ["revision"] = data["revision"], ["files"] = data["files"] };
        }
        JObject Document(string file) => ReadJson(new MemoryStream(files[file]),file);
        foreach (var row in rows)
        {
            string prefix = $"scenes/home/{row["id"]}/", key = "Home/" + row["id"];
            if (!files.ContainsKey(prefix+"dialogue.json")) continue;
            string prefab = (string)row["prefab"];
            var script = new[]{"jp","gl","cn"}.Select(r => scripts.GetValueOrDefault(r)?[prefab] as JArray).ToArray();
            if (script.All(a => a == null)) continue;
            var captions = Catalog.Locales.Select(lang => "subtitles/"+lang+".json").Where(f => files.ContainsKey(prefix+f))
                .ToDictionary(name => name,name => Document(prefix+name));
            var layout = DialogExport.Layout(Document(prefix+"dialogue.json"), captions, script);
            var groups = new JObject();
            foreach (var (name,content) in layout)
            {
                if (baseline.Current.Files.ContainsKey(prefix+name)) continue;
                files[prefix+name] = Store.Bytes(content);
                groups[Path.GetFileNameWithoutExtension(name)] = content["actions"].Count();
            }
            if (groups.HasValues) details[key]["timedSubtitleGroups"] = groups;
        }
        Store.Create(root,"sources.json",Store.Bytes(sources));
    }
}
