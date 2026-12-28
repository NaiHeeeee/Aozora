// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        // Enum values index the installed localization keys, not translated labels.
        static readonly string[] SchoolKeys = ("None Hyakkiyako RedWinter Trinity Gehenna Abydos Millennium Arius " +
            "Shanhaijing Valkyrie WildHunt SRT SCHALE ETC Tokiwadai Sakugawa Highlander").Split(' ');
        static readonly string[] ClubKeys = ("None Engineer CleanNClearing KnightsHospitaller IndeGEHENNA IndeMILLENNIUM " +
            "IndeHyakkiyako IndeShanhaijing IndeTrinity FoodService Countermeasure BookClub MatsuriOffice GourmetClub " +
            "HoukagoDessert RedwinterSecretary Schale TheSeminar AriusSqud Justice Fuuki Kohshinjo68 Meihuayuan " +
            "SisterHood GameDev anzenkyoku RemedialClass SPTF TrinityVigilance Veritas TrainingClub Onmyobu Shugyobu " +
            "Endanbou NinpoKenkyubu Class227 EmptyClub Emergentology RabbitPlatoon PandemoniumSociety HotSpringsDepartment " +
            "TeaParty PublicPeaceBureau Genryumon BlackTortoisePromenade LaborParty KnowledgeLiberationFront Hyakkayouran " +
            "ShinySparkleSociety AbydosStudentCouncil CentralControlCenter FreightLogisticsDepartment OccultClub PrefectBrigade " +
            "FreeTradeCartel NicomediasTroop PublishingDepartment FoxSquad").Split(' ');
        static readonly string[] SortKeys = { "Default", "NameUp", "NameDown", "IdUp", "IdDown", "School", "Club" };
        readonly Dictionary<string, double> seconds = new();
        readonly System.Random picker = new();
        SceneInfo tracked;
        double since;
        Thumbnails thumbnails;
        GUIStyle selectorField;
        int schoolId, clubId, sortMode, dropdown;
        int[] options;
        float optionScroll;
        bool showTime;
        internal bool SelectorLoaded => thumbnails != null;
        internal bool IsFavorite(SceneInfo scene) => favorites.Contains(scene.Key);

        internal SceneInfo PickStartup(Library library, SceneInfo preferred)
        {
            if (!RandomStartup || preferred == null) return preferred;
            var choices = library.Scenes.Where(item => item.Scenario == preferred.Scenario &&
                (!StartupFavorites || IsFavorite(item))).ToArray();
            return choices.Length == 0 ? preferred : choices[picker.Next(choices.Length)];
        }

        internal void TrackScene(SceneInfo scene)
        {
            if (tracked == scene) return;
            if (tracked != null)
            {
                double total = SceneSeconds(tracked);
                seconds[tracked.Key] = total;
                if (remember) PlayerPrefs.SetFloat(tracked.Key + "/seconds", (float)total);
            }
            tracked = scene;
            since = Time.timeAsDouble;
        }

        internal void SnapshotTime()
        {
            if (remember && tracked != null)
                PlayerPrefs.SetFloat(tracked.Key + "/seconds", (float)SceneSeconds(tracked));
        }

        internal double SceneSeconds(SceneInfo scene)
        {
            if (!seconds.TryGetValue(scene.Key, out double elapsed))
            {
                float stored = remember ? PlayerPrefs.GetFloat(scene.Key + "/seconds") : 0;
                seconds[scene.Key] = elapsed = float.IsFinite(stored) && stored >= 0 ? stored : 0;
            }
            return elapsed + (scene.Key == tracked?.Key ? Time.timeAsDouble - since : 0);
        }

        internal SceneInfo[] SelectorResults(Library library, bool scenario, string query, bool onlyFavorites,
            int school = 0, int club = 0, int order = 0)
        {
            return SceneSearch.Filter(library, scenario ? SceneScope.Scenario : SceneScope.Home, query, Strings.Locale,
                onlyFavorites ? IsFavorite : null, school, club, order);
        }

        internal void ReleaseSelector()
        {
            SaveBrowser();
            thumbnails?.Dispose();
            thumbnails = null;
            options = null;
            dropdown = 0;
            StopSelectorDrag();
            Typing = false;
            results = null;
        }

        string Category(bool school, int id)
        {
            var keys = school ? SchoolKeys : ClubKeys;
            if (id < 0 || id >= keys.Length) return id.ToString();
            if (Strings.Count == 0) return (school ? "学校 " : "社团 ") + id;
            return Strings.Get(school ? "School" : "Club", keys[id],
                id == 0 ? (school ? "全部学校" : "全部社团") : keys[id]);
        }

        // A press can become a scroll even when it starts on a card or its favorite button.
        sealed class ListMotion
        {
            Vector2 start, end;
            bool held, moved, thumb, click;
            float grab, speed, movedAt;

            internal void Stop()
            {
                held = click = false;
                speed = 0;
            }

            internal bool Clicked(Rect box) => click && box.Contains(start) && box.Contains(end);
            internal bool Crossed(Rect box) => click && box.Contains(start) != box.Contains(end);

            internal Rect Move(Rect area, Rect rail, float total, ref float offset, bool elastic, bool interactive = true)
            {
                var e = Event.current;
                var p = e.mousePosition;
                float limit = Mathf.Max(0, total - area.height);
                float grip = limit > 0 ? Mathf.Max(rail.width, rail.height * area.height / total) : rail.height;
                float track = rail.height - grip;
                float Top(float pos) => rail.y + (limit > 0 ? Mathf.Clamp01(pos / limit) * track : 0);
                click = false;
                if (!interactive) return new Rect(rail.x, Top(offset), rail.width, grip);
                if (e.type == EventType.Ignore || e.type == EventType.MouseLeaveWindow) Stop();
                if (e.type == EventType.ScrollWheel && (area.Contains(p) || rail.Contains(p)))
                {
                    Stop();
                    offset = Mathf.Clamp(offset + e.delta.y * (100f / 3), 0, limit);
                    e.Use();
                }
                if (e.type == EventType.MouseDown && e.button == 0 && (area.Contains(p) || rail.Contains(p)))
                {
                    start = p;
                    held = true;
                    moved = false;
                    speed = 0;
                    thumb = limit > 0 && rail.Contains(p);
                    grab = thumb ? p.y - Top(offset) : p.y + offset;
                    if (thumb && (grab < 0 || grab > grip)) grab = grip / 2;
                }
                if (held && e.button == 0 && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag))
                {
                    moved |= (p - start).sqrMagnitude > 25;
                    if (thumb) offset = limit * Mathf.Clamp01((p.y - rail.y - grab) / track);
                    else if (moved && limit > 0)
                    {
                        float target = grab - p.y;
                        float bounded = Mathf.Clamp(target, 0, limit);
                        float beyond = target - bounded;
                        if (elastic) bounded += beyond * .55f / (1 + Mathf.Abs(beyond) * .55f / area.height);
                        float dt = Mathf.Max(.001f, Time.unscaledDeltaTime);
                        speed = Mathf.Lerp(speed, (bounded - offset) / dt, 10 * dt);
                        movedAt = Time.unscaledTime;
                        offset = bounded;
                    }
                    e.Use();
                }
                if (held && e.button == 0 && e.type == EventType.MouseUp)
                {
                    held = false;
                    end = p;
                    click = !thumb && !moved && (p - start).sqrMagnitude <= 25 && area.Contains(p);
                    if (Time.unscaledTime - movedAt > .1f) speed = 0;
                    e.Use();
                }
                if (e.type == EventType.Repaint && !held)
                {
                    float dt = Time.unscaledDeltaTime;
                    float bound = Mathf.Clamp(offset, 0, limit);
                    if (elastic && offset != bound)
                    {
                        offset = Mathf.SmoothDamp(offset, bound, ref speed, .1f, Mathf.Infinity, dt);
                        if (Mathf.Abs(bound - offset) < .05f) { offset = bound; speed = 0; }
                    }
                    else
                    {
                        speed *= Mathf.Pow(.135f, dt);
                        if (Mathf.Abs(speed) < 1) speed = 0;
                        offset += speed * dt;
                    }
                }
                if (!elastic || limit == 0) offset = Mathf.Clamp(offset, 0, limit);
                return new Rect(rail.x, Top(offset), rail.width, grip);
            }
        }

        readonly ListMotion gridMotion = new(), optionMotion = new();

        internal void StopSelectorDrag()
        {
            gridMotion.Stop();
            optionMotion.Stop();
        }

        string noticeTitle, noticeDetail;
        float noticeStart;
        bool updateRestored = Array.IndexOf(Environment.GetCommandLineArgs(), "--update-rollback") >= 0;

        void ListNotice(string key, string suffix = "")
        {
            noticeTitle = Strings.Get("Toast", key + "Title", "场景列表已刷新");
            noticeDetail = Strings.Get("Toast", key + "Detail", "变更数量  ") + suffix;
            noticeStart = Time.unscaledTime;
        }

        bool ListNoticeVisible => !string.IsNullOrEmpty(noticeTitle) && Time.unscaledTime - noticeStart < 3;

        Rect NoticeLane(float width, float height)
        {
            var name = NameRect;
            var tools = WindowRect(3);
            float free = UiWidth - 2 * Mathf.Max(name.xMax + 72, UiWidth - tools.x + 12);
            bool below = free < 286;
            float top = below ? Mathf.Max(84, SetPaper.yMax + 12) : 16;
            return Center(UiWidth / 2, top + height / 2, Mathf.Min(width, below ? 326 : free), height);
        }

        void DrawListNotice()
        {
            if (updateRestored && !Expanded && Event.current.type == EventType.Repaint)
            {
                updateRestored = false;
                noticeTitle = ShortcutLabel("程序更新未完成", "程式更新未完成", "Update failed", "更新できませんでした");
                noticeDetail = ShortcutLabel("已恢复并启动原版本", "已還原並啟動原版本", "Previous version restored", "以前の版を復元しました");
                noticeStart = Time.unscaledTime;
            }
            float age = Time.unscaledTime - noticeStart;
            if (Expanded || !ListNoticeVisible || Event.current.type != EventType.Repaint) return;
            var previous = GUI.matrix;
            BeginSurface();
            var box = NoticeLane(364, 62);
            box.y -= (box.yMax + 8) * Slide(Mathf.Min(age, 3 - age), .23f, 0);
            Surface(box, Night, 12);
            UiArt.Draw(Center(box.x + 30, box.center.y, 36), UiIcon.Info, tint:Sky);
            Type(new Rect(box.x + 57, box.y + 7, box.width - 71, 25), noticeTitle, 16, Color.white, true);
            Type(new Rect(box.x + 57, box.y + 32, box.width - 71, 22), noticeDetail, 13, Sky);
            GUI.matrix = previous;
        }

        CancellationTokenSource refreshCancel;
        ReadMeter refreshMeter;
        Task<(Library candidate, int changes)> refresh;
        Library refreshOwner;
        bool refreshStatus;

        internal void RefreshIndex(Library library, bool allowEmpty, bool status)
        {
            if (refresh != null) return;
            refreshCancel = new CancellationTokenSource();
            var token = refreshCancel.Token;
            refreshOwner = library;
            refreshStatus = status;
            if (status) AssetMessage = ShortcutLabel("校验中", "驗證中", "Verifying", "検証中");
            var meter = refreshMeter = new ReadMeter();
            refresh = Task.Run(() => library.PrepareRefresh(allowEmpty, token, meter.Report), token);
        }

        internal bool Refreshing => refresh != null;
        internal void CancelRefresh() => refreshCancel?.Cancel();

        internal void PollRefresh(Library library)
        {
            if (refresh == null) return;
            if (library != refreshOwner) CancelRefresh();
            if (!refresh.IsCompleted) return;
            try
            {
                var update = refresh.GetAwaiter().GetResult();
                if (refreshCancel.IsCancellationRequested) return;
                int changed = library.ApplyRefresh(update);
                if (remember && changed != 0)
                {
                    DefaultScene = library.Find(PlayerPrefs.GetString("DefaultScene"))?.Key;
                    foreach (var scene in library.Scenes)
                        if (PlayerPrefs.GetInt(scene.Key + "/favorite") == 1) favorites.Add(scene.Key);
                }
                thumbnails?.Dispose();
                thumbnails = null;
                InvalidateBrowser();
                if (Reporting)
                {
                    AssetMessage = ShortcutLabel("刷新完成", "重新整理完成", "Refreshed", "更新しました");
                    ReadStatus(library);
                }
                else if (!refreshStatus) ListNotice("Reload", changed.ToString());
            }
            catch (Exception ex)
            {
                if (refreshCancel.IsCancellationRequested) return;
                Debug.LogWarning("Cannot refresh scene index: " + ex.Message);
                if (Reporting) { AssetMessage = LoadError(ex); return; }
                if (refreshStatus) return;
                noticeStart = Time.unscaledTime;
                noticeTitle = ShortcutLabel("刷新失败", "重新整理失敗", "Refresh failed", "更新できません");
                noticeDetail = ShortcutLabel("保留原列表", "保留原清單", "Previous list kept", "元のリストを保持しました");
            }
            finally
            {
                refreshCancel.Dispose();
                refreshCancel = null;
                refreshMeter = null;
                refreshOwner = null;
                refresh = null;
            }
        }
    }
}
