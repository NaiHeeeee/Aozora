// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System.Security.Cryptography;
using LumaDeck;
using LumaDeck.Tools;
using Newtonsoft.Json.Linq;
using static LumaDeck.NativeFiles;
using static NativeFixture;

using var signer = RSA.Create(2048);
ResumeChecks.Run(signer);
using var src = new NativeFixture();
using var scratch = new NativeFixture();
string channel = Under(scratch.Root, "releases");
string dest = Under(scratch.Root, "player");
string modulus = Signing.Modulus(signer);
string index = Under(channel, "resources.json");
ResourceUpdate Read(string to, string folder = null, string key = null) =>
    ResourceUpdate.Read(to, folder ?? channel, "", modulus, default, key);
JObject Manifest() => ResourceUpdate.Verify(File.ReadAllBytes(index), modulus);
JObject Report(int n) => NativeFiles.Json(Under(channel, $"release-{n}.json"));
void Publish(long n) => PackBuilder.Build(Library.Open(src.Root), channel, n, signer);

src.Asset("shared","bundle","test pair");
for (int i = 1; i <= 10; i++)
{
    var scene = src.Scene("home", i.ToString());
    string id = "main-" + i;
    src.Asset(id,"bundle",id);
    scene["main"] = id;
    if (i <= 2) scene["dependencies"] = new JArray("shared");
}
string captions = "scenes/home/1/subtitles/en.json";
src.Documents["scenes/home/1/dialogue.json"] = JObject.Parse(
    "{'events':[{'id':'a','group':1,'line':1,'ms':{'jp':30}}],'actions':[{'name':'Talk_01_M','group':1,'count':1}]}");
src.Documents[captions] = JObject.Parse("{'lines':[{'event':'a','text':'Before','ms':30}],'script':[],'actions':[]}");
src.Publish();
Publish(1);
string original = Under(scratch.Root,"first");
PackBuilder.Export(channel,original,Array.Empty<string>(),signer);
Check(Report(1)["upload"].Count() == 11, "one file per owner set");
var body = Manifest();
ResumeChecks.Shared(channel, Under(scratch.Root, "multi-resume"), modulus);
using (var source = new NativeFixture())
{
    source.Scene("home", "1")["music"] = "5";
    source.Scene("home", "2");
    var song = source.Asset("song", "audio", "test audio object");
    source.Music.Add(JObject.Parse("{'id':'5','title':'Track','asset':'song','gain':1,'loopStart':0,'loopEnd':0}"));
    source.Publish();
    string feed = Under(scratch.Root, "full-feed"), target = Under(scratch.Root, "full-player");
    var native = Library.Open(source.Root);
    PackBuilder.Build(native, feed, 1, signer);
    var full = ResourceUpdate.Verify(File.ReadAllBytes(Under(feed, "resources.json")), modulus);
    full["format"] = 2;
    full["minimumInstaller"] = 2;
    full["assets"] = source.Assets;
    full["scenes"] = new JArray();
    full["music"] = new JArray();
    full["artwork"] = new JArray();
    foreach (var item in FullCatalog.Describe(native, source.Assets))
    {
        item.Data["version"] = 1;
        ((JArray)full[item.IsScene ? "scenes" : item.Kind == ResourceKind.Music ? "music" : "artwork"]).Add(item.Data);
    }
    ResourceUpdate Plan(JObject manifest, string key = null) =>
        new(target, new ResourceTransport(feed, ""), manifest, default, key, false);
    var badCatalog = (JObject)full.DeepClone();
    badCatalog["minimumInstaller"] = 3;
    Reject(() => Plan(badCatalog), "newer installer required");
    badCatalog["minimumInstaller"] = 2.1;
    Reject(() => Plan(badCatalog), "non-integer installer version");
    badCatalog = (JObject)full.DeepClone();
    badCatalog["music"] = new JArray();
    Reject(() => Plan(badCatalog), "missing music reference");
    badCatalog = (JObject)full.DeepClone();
    ((JArray)badCatalog["scenes"][0]["assetIds"]).Add("unknown");
    Reject(() => Plan(badCatalog), "unknown asset reference");
    var focused = Plan(full, "Home/1");
    var sceneOnly = focused.Items.Where(i => i.IsScene).ToList();
    Check(focused.FullLibrary && sceneOnly.Single().Key == "Home/1" &&
        focused.ExpandSelection(sceneOnly).Select(i => i.Key).ToHashSet().SetEquals(new[] { "Home/1", "Music/5" }),
        "single scene includes its track and no unrelated scene");
    string pack = Under(feed, (string)full["parts"][(string)source.Assets["song"]["sha256"]]["pack"] + ".ldpack");
    var payload = File.ReadAllBytes(pack);
    File.WriteAllBytes(pack, payload[..^1]);
    var interrupted = focused.Apply(sceneOnly, default);
    Check(interrupted.Failed.ContainsKey("Music/5") && interrupted.Installed.Count == 0 &&
        !File.Exists(Under(target, "library.json")), "incomplete dependency set published");
    File.WriteAllBytes(pack, payload);
    var samples = new List<LibraryCheck.Progress>();
    var recovered = focused.Recheck(default, samples.Add);
    Check(recovered.Apply(recovered.Items.Where(i => i.IsScene), default, report: samples.Add).Installed.Count == 2 &&
        recovered.Recheck(default, samples.Add).Items.Count == 0 && Plan(full).Items.Single().Key == "Home/2",
        "v2 retry, linked install and scoped recheck");
    foreach (var phase in new[] { ReadPhase.Transfer, ReadPhase.Merge, ReadPhase.Publish, ReadPhase.Scenes,
        ReadPhase.Files, ReadPhase.Catalog, ReadPhase.Inventory, ReadPhase.Compare, ReadPhase.LocalFiles })
        Check(samples.Any(s => s.Phase == phase), "missing update phase " + phase);
    var local = samples.Where(s => s.Phase == ReadPhase.LocalFiles).ToArray();
    Check(local.Length > 0 && local.Select(s => s.Current).Distinct().Count() == local.Length &&
        local.Last().Bytes == local.Last().TotalBytes && local.Last().Total == local.Length,
        "scoped recheck accounts for each local file once");
    Console.WriteLine("PASS catalog, transfer, publication and scoped file progress.");
    using (File.Open(Path.Combine(target, Path.GetRelativePath(source.Root, song)), FileMode.Open, FileAccess.Read, FileShare.None))
        Check(Plan(full, "Home/2").Items.Single().Key == "Home/2", "a card check read another scene's track");
    Console.WriteLine("PASS v2 catalog validation, automatic dependencies, interrupted install and scoped recheck.");
}
var feedProgress = new List<LibraryCheck.Progress>();
var rows = ResourceUpdate.Read(dest, channel, "", modulus, default, report: feedProgress.Add);
var indexProgress = feedProgress.Single(s => s.Phase == ReadPhase.Feed);
Check(indexProgress.Bytes == new FileInfo(index).Length && indexProgress.Bytes == indexProgress.TotalBytes &&
    feedProgress.Any(s => s.Phase == ReadPhase.Signature), "offline feed byte count and signature stage");
Check(rows.Items.Count == 10 && rows.Items.All(i=>i.IsNew && i.Available), "first check");
Check(!Directory.Exists(dest), "read-only check");
var empty = Store.Initialize(Under(scratch.Root, "initialized"));
var firstInstall = Read(empty.Root, key: "Home/1");
Check(firstInstall.Items.Single().IsNew && firstInstall.Apply(firstInstall.Items, default).Installed.Single() == "Home/1",
    "first signed install into an initialized library");
var seeded = Library.Open(empty.Root);
Check(seeded.Scenes.Single().Key == "Home/1" && seeded.RevisionId != empty.RevisionId,
    "signed install switched the empty catalog");
Reject(() => Store.Activate(empty.Root, empty.RevisionId), "rollback to empty after a signed install");
Check(Library.Open(empty.Root).RevisionId == seeded.RevisionId, "failed rollback changed the installed revision");
Check(rows.Bytes(rows.Items.Take(2)) < rows.Items.Take(2).Sum(i => rows.Bytes(new[]{i})), "shared bytes");
Check(Read(dest,key:"Home/1").Items.Single().Key == "Home/1", "single selection");
Check(Read(dest,key:"Home/90").Items.Count == 0, "no unrelated items");
Reject(()=>Store.CheckSpace(2,1),"insufficient storage");
Reject(()=>ResourceUpdate.Check(dest,channel,"",default),"untrusted signing key");
Reject(()=>new ResourceTransport("http://localhost/example",""),"plain HTTP");
Reject(()=>new ResourceTransport("https://user@localhost/feed",""),"credential URI");
var envelope = NativeFiles.Json(index);
envelope["content"] = Convert.ToBase64String(new byte[]{1,2,3});
Reject(()=>ResourceUpdate.Verify(Store.Bytes(envelope),modulus),"invalid signature");
foreach (string file in new[]{ "../scene.json", "voices/../../bad", "tools/app.exe", "scene.json:stream", "subtitles\\ja.json" })
{
    var copy=(JObject)body.DeepClone();
    copy["scenes"][0]["files"][file] = copy["scenes"][0]["files"]["scene.json"];
    Reject(()=>new ResourceUpdate(dest,new ResourceTransport(channel,""),copy,default,null,false),file);
}
var malformed = (JObject)body.DeepClone();
((JObject)malformed["parts"]).Properties().First().Value["offset"] = long.MaxValue;
Reject(()=>new ResourceUpdate(dest,new ResourceTransport(channel,""),malformed,default,null,false),"overflowing part");
using (var cancel = new CancellationTokenSource())
{
    try { rows.Apply(rows.Items,cancel.Token,(_,_,_)=>cancel.Cancel()); throw new Exception("cancellation ignored"); }
    catch (OperationCanceledException) { }
    Check(!File.Exists(Under(dest,"library.json")),"cancelled install committed");
}

string PackOf(string id) => Under(channel, (string)body["parts"][(string)src.Assets[id]["sha256"]]["pack"]+".ldpack");
var single=PackOf("main-5");
var data=File.ReadAllBytes(single);
File.WriteAllBytes(single,data[..^1]);
var partial=rows.Apply(rows.Items,default);
Check(partial.Installed.Count==9 && partial.Failed.Keys.Single()=="Home/5","independent partial success");
Check(partial.FailedPacks["Home/5"].Single()==Path.GetFileName(single),"partial failure identifies damaged pack");
Check(Library.Open(dest).Find("Home/5")==null,"unfinished item visible");
var retry=rows.Recheck(default);
Check(retry.Items.Count==1 && retry.Bytes(retry.Items)==data.Length,"only missing pack on retry");
File.WriteAllBytes(single,data);
var cachedFile = Path.Combine(dest, ".updates", Path.GetFileName(single));
using (var locked = File.Open(cachedFile, FileMode.CreateNew, FileAccess.Write, FileShare.None))
{
    locked.Write(data);
    var blocked = retry.Apply(retry.Items, default);
    Check(blocked.Failed.Keys.Single() == "Home/5" && blocked.Installed.Count == 0, "locked cache reports affected item");
}
File.Delete(cachedFile);
var complete=retry.Apply(retry.Items,default);
var after=Read(dest);
Check(complete.Installed.Single()=="Home/5" && after.CurrentCount==10 && after.Bytes(after.Items)==0,"idempotent install");
Reject(()=>rows.Apply(rows.Items,default),"stale plan");
var expectedIndex=Library.Open(dest).Current.IndexHash;
Store.Activate(dest,partial.Revision);
Check(Library.Open(dest).Scenes.Count==9,"rollback");
var restore=Read(dest);
Check(restore.Items.Single().Key=="Home/5" && restore.Bytes(restore.Items)==0,"reuse verified prior catalog after rollback");
var history=Under(dest,"catalogs/"+complete.Revision+"/scenes/home/5/scene.json");
var valid=File.ReadAllBytes(history);
File.WriteAllBytes(history,new byte[valid.Length]);
var invalid=Read(dest);
Check(invalid.Bytes(invalid.Items)>0,"corrupt historical document not reused");
Reject(()=>restore.Apply(restore.Items,default),"historical file changed after check");
Check(Library.Open(dest).RevisionId==partial.Revision,"historical change did not activate new revision");
File.WriteAllBytes(history,valid);
Check(restore.Apply(restore.Items,default).Installed.Single()=="Home/5" &&
    Library.Open(dest).Current.IndexHash==expectedIndex,"offline restore");
Store.Activate(dest,complete.Revision);
var pair=PackOf("shared");
var saved=File.ReadAllBytes(pair);
var ruined=(byte[])saved.Clone();
ruined[0]^=1;
File.WriteAllBytes(pair,ruined);
var fresh=Read(Under(scratch.Root,"fresh"));
var result=fresh.Apply(fresh.Items,default);
Check(result.Installed.Count==8 && result.Failed.Keys.Order().SequenceEqual(new[]{"Home/1","Home/2"}),"shared failure scope");
Check(result.FailedPacks.Count==2 && result.FailedPacks.Values.All(files=>files.Single()==Path.GetFileName(pair)),"shared pack report");
var missing=fresh.Recheck(default);
Check(missing.Bytes(missing.Items)==saved.Length,"validated unrelated files reused");
File.WriteAllBytes(pair,saved);
Check(missing.Apply(missing.Items,default).Installed.Count==2,"shared retry");
Check(Library.Open(dest).Current.IndexHash==Library.Open(fresh.Root).Current.IndexHash,"order-independent result");
Check(!Directory.EnumerateFiles(Under(fresh.Root,".updates"),"*.ldpack").Any(),"no completed packs left after retry");
string sharedPath = Under(fresh.Root,ObjectName("bundle",(string)src.Assets["shared"]["sha256"]));
var sharedContent = File.ReadAllBytes(sharedPath);
File.WriteAllBytes(sharedPath,new byte[]{1,2,3});
var damaged = Read(fresh.Root);
Check(damaged.CurrentCount == 8 && damaged.Items.Count == 2 && damaged.Items.All(r => !r.Available),
    "damaged unchanged shared object is reported for both owners");
File.Move(sharedPath, sharedPath+".held");
var repair = Read(fresh.Root);
Check(repair.Items.Count == 2 && repair.Bytes(repair.Items) == sharedContent.Length &&
    repair.Apply(repair.Items,default).Installed.Count == 2 && File.ReadAllBytes(sharedPath).SequenceEqual(sharedContent),
    "missing unchanged shared object is restored once");
var beforeCancel = Library.Open(fresh.Root).RevisionId;
Publish(2);
Check(Report(2)["upload"].Count()==0 && Report(2)["changed"].Count()==0,"repeat release");
Reject(()=>Publish(2),"version reuse");
src.Documents[captions]["lines"][0]["text"]="After";
src.Publish();
Publish(3);
Check(Report(3)["upload"].Count()==1 && Report(3)["changed"].Single().ToString()=="Home/1","one caption change");
var patch=Read(dest);
using (var stop = new CancellationTokenSource())
{
    var interrupted = Read(fresh.Root);
    try
    {
        interrupted.Apply(interrupted.Items,stop.Token,(_,_,step) => { if(step == "verify") stop.Cancel(); });
        throw new Exception("interrupted verification published changes");
    }
    catch(OperationCanceledException) { }
    var resume = Read(fresh.Root);
    Check(Library.Open(fresh.Root).RevisionId == beforeCancel && resume.Items.Count == 1 && resume.Bytes(resume.Items) == 0,
        "verified pack survives cancellation before publish");
    Check(resume.Apply(resume.Items, default).Installed.Count == 1,"resume staged install");
}
Check(patch.Items.Count==1 && !patch.Items[0].IsNew &&
    patch.Bytes(patch.Items)==new FileInfo(src.CatalogFile(captions)).Length,"only subtitle transferred");
var earlier=Library.Open(dest);
var beforePath=Under(earlier.Current.Directory,captions);
var before=File.ReadAllBytes(beforePath);
File.AppendAllText(beforePath," ");
Check(!Read(dest).Items.Single().Available,"modified local caption");
Reject(()=>patch.Apply(patch.Items,default),"late local edit");
Check(Library.Open(dest).RevisionId==earlier.RevisionId,"late edit preserved previous revision");
File.WriteAllBytes(beforePath,before);
var update=patch.Recheck(default);
Check(update.Apply(update.Items,default).Installed.Single()=="Home/1","upgrade");
Check((string)Library.Open(dest).Current.Document(captions)["lines"][0]["text"]=="After","caption contents");
Reject(()=>Read(dest,original),"older catalog");
var subset=Under(scratch.Root,"selected");
PackBuilder.Export(channel,subset,new[]{"Home/1"},signer);
var limited=Read(Under(scratch.Root,"selected-player"),subset);
Check(limited.Items.Count==1 && limited.Apply(limited.Items,default).Installed.Single()=="Home/1","historical offline packages");
var direct=Read(Under(scratch.Root,"direct"));
direct.Apply(direct.Items,default);
Check(Library.Open(direct.Root).Current.IndexHash==Library.Open(dest).Current.IndexHash,"direct and incremental match");
var demoSource=Under(scratch.Root,"demo");
var demo=Under(scratch.Root,"sample");
PackBuilder.Demo(demoSource,1);
PackBuilder.Build(Library.Open(demoSource),demo,1,signer,test:true);
var check=Read(dest,demo);
Check(check.TestOnly && check.Items.Count==0,"ordinary clients skip test data");
Console.WriteLine("PASS resource transport, signature, deltas, partial installs, retry, conflicts, rollback and clean installation.");
RegionChecks.Run(src.Root, Under(scratch.Root,"regions"));
if (args.Length == 1) VoiceChecks.Run(args[0]);
