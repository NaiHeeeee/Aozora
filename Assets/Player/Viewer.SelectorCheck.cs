// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#if AOZORA_SPINE_TESTS
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        internal SceneInfo[] Listed => results ?? System.Array.Empty<SceneInfo>();
        internal float ListOffset => scroll;
        internal float OptionsOffset => optionScroll;
        internal int OpenFilter => dropdown;
        internal string Search => filter;
        internal string HoverKey => hint;
        internal string Notice => noticeTitle + noticeDetail;
        internal bool TipAt(Vector2 pixel) => hintRect.Contains(pixel / UiScale) && Time.unscaledTime - hintAt >= .38f;
        internal static Rect FilterBox(int kind) => Choice(kind);
        internal Rect FilterOptions => Grow(BrowserChoices, -8);
        internal int FilterIndex(int value) => System.Array.IndexOf(options, value);
        internal bool DurationShown => showTime;
        internal int FocusIndex => place.active;
        internal string ScrollAnchor => place.anchor;
        internal int AnchorIndex => place.first;
        internal float AnchorOffset => place.offset;
        internal bool HasSchoolView => place.scope == SceneScope.Home && schoolId == 4 && clubId == 0 &&
            sortMode == 4 && filter == "1" && !favoritesOnly;

        internal bool SavedLocationMatches()
        {
            if (!PlayerPrefs.HasKey(LibraryPrefs)) return false;
            var saved = JsonUtility.FromJson<LibraryPosition>(PlayerPrefs.GetString(LibraryPrefs));
            return saved != null && saved.root == place.root && saved.scope == place.scope && saved.query == filter &&
                saved.school == schoolId && saved.club == clubId && saved.sort == sortMode &&
                saved.favorites == favoritesOnly && saved.duration == showTime &&
                saved.active == place.active && saved.focus == place.focus && saved.first == place.first &&
                saved.anchor == place.anchor && Mathf.Abs(saved.offset - place.offset) < .0001f;
        }
    }

    public sealed partial class Viewer
    {
        static bool SameScenes(SceneInfo[] shown, IEnumerable<SceneInfo> expected)
        {
            var scenes = new HashSet<SceneInfo>(expected);
            return shown.Length == scenes.Count && scenes.SetEquals(shown);
        }

        IEnumerator CheckSelector(string phase)
        {
            var home = library.Find("Home/10088");
            var story = library.Find("Scenario/9000200001");
            Debug.Log($"PROBE_SELECTOR phase={phase} size={Screen.width}x{Screen.height} first={current.Info.Key} default={deck.DefaultScene} locale={deck.Strings.Locale}");
            Expect(AudioListener.volume == 0 && remember == (phase != "flow") && tray == null &&
                Application.productName == AppIdentity.TestName, "isolated selector test");
            if (failures != 0) yield break;
            var grid = Deck.BrowserList;
            var close = Pixel(Deck.BrowserClose);
            var reset = Pixel(Deck.BrowserClear);
            var clear = Pixel(new Vector2(Deck.QueryBox.xMax - 22, Deck.QueryBox.center.y));
            var onlySaved = Pixel(Deck.BrowserSaved);
            var duration = Pixel(Deck.BrowserTime);
            var random = Pixel(Deck.BrowserRandom);

            IEnumerator Ready()
            {
                while (wanted != null || pending != null) yield return null;
                current.Actor.Skip();
                yield return new WaitForSecondsRealtime(.45f);
            }

            IEnumerator SearchFor(string query)
            {
                yield return EnterText(Pixel(Deck.QueryBox), query);
                Expect(deck.Typing && deck.Search == query, "search " + query + " got " + deck.Search);
            }

            IEnumerator OpenScope(SceneScope scope)
            {
                yield return ClickPanel(LibraryControl);
                yield return ClickPanel(reset);
                if (scope != SceneScope.All) yield return ClickPanel(Pixel(Deck.ScopeTab((int)scope)));
                Expect(deck.Expanded && deck.Search == "" && !deck.BrowserFavorites, "open clean " + scope);
            }

            IEnumerator Choose(int kind, int value)
            {
                yield return ClickPanel(Pixel(Deck.FilterBox(kind)));
                Expect(deck.OpenFilter == kind, "open filter " + kind);
                if (deck.OpenFilter != kind) yield break;
                var box = deck.FilterOptions;
                int index = deck.FilterIndex(value);
                Expect(index >= 0, $"filter {kind} contains {value}");
                if (index < 0) yield break;
                float row = index * 38 + 18 - deck.OptionsOffset;
                if (row < 0 || row > box.height)
                    yield return PanelEvent(EventType.ScrollWheel, Pixel(box), (row - box.height / 2) * .03f);
                yield return ClickPanel(Pixel(new Vector2(box.center.x, box.y + index * 38 + 18 - deck.OptionsOffset)));
                Expect(deck.OpenFilter == 0 && deck.Expanded && pending == null, "choose without opening a scene");
            }

            IEnumerator Pin()
            {
                var active = current;
                yield return ClickPanel(Control(4));
                Expect(deck.MenuVisible && !deck.SettingsVisible && !deck.Music.Visible, "scene options only");
                yield return ClickPanel(SceneOption(4));
                Expect(deck.MenuVisible && !deck.Music.Visible && current == active && pending == null, "default toggle does not open music");
                yield return PanelKey(KeyCode.Escape);
                Expect(!deck.Popup && !deck.Expanded, "return to playback");
            }

            IEnumerator Favorites()
            {
                yield return ClickPanel(Control(4));
                yield return ClickPanel(Pixel(Deck.SceneFooter));
                Expect(deck.Expanded && deck.BrowserFavorites && deck.Search == "" &&
                    deck.Listed.SequenceEqual(library.Scenes.Where(deck.IsFavorite)), "favorites shortcut covers both categories");
            }

            IEnumerator Drag(Vector2 from, Vector2 to)
            {
                yield return PanelEvent(EventType.MouseDown, Pixel(from));
                yield return PanelEvent(EventType.MouseDrag, Pixel(to));
                yield return PanelEvent(EventType.MouseUp, Pixel(to));
            }

            IEnumerator Tip(Vector2 point, string key, string label)
            {
                testHover = point;
                yield return new WaitForSecondsRealtime(.52f);
                string locale = deck.Strings.Locale;
                yield return Capture($"list-tip-{locale}-{key}");
                Expect(deck.HoverKey == label && deck.TipAt(point) && deck.Expanded &&
                    deck.OpenFilter == 0 && GUIUtility.hotControl == 0, "localized selector tip " + key);
                Debug.Log($"PROBE_LIST_TIP locale={locale} key={key} length={deck.HoverKey?.Length} x={point.x:F2} y={point.y:F2}");
                testHover = null;
            }

            yield return Ready();
            if (phase != "flow")
            {
                Expect(current.Info == (phase == "last" ? story : home), "restart choice");
                if (phase == "last")
                {
                    Expect(deck.DefaultScene == null && !deck.IsFavorite(home) && deck.IsFavorite(story) &&
                        deck.FavoriteOrder(home) < 0 && deck.FavoriteOrder(story) >= 0, "restored last and independent story favorite");
                    yield break;
                }

                if (phase == "write")
                {
                    deck.SetRandomStartup(false, false);
                    foreach (var item in new[] { home, story }) if (deck.IsFavorite(item)) deck.Favorite(item);
                    if (deck.DefaultScene == home.Key) deck.SetDefault(home);
                    yield return Pin();
                    yield return OpenScope(SceneScope.Home);
                    yield return SearchFor("10088");
                    yield return ClickPanel(TileControl(0, true));
                    yield return ClickPanel(close);
                    yield return OpenScope(SceneScope.Scenario);
                    yield return SearchFor("9000200001");
                    yield return ClickPanel(TileControl(0, true));
                    yield return ClickPanel(TileControl(0));
                    yield return Ready();
                    Expect(current.Info == story && PlayerPrefs.GetString("Last") == story.Key, "last story before restart");

                    // Keep the selected browser card distinct from the playing story and the startup default.
                    yield return OpenScope(SceneScope.Home);
                    yield return Choose(1, 4);
                    yield return Choose(3, 4);
                    yield return SearchFor("1");
                    yield return PanelKey(KeyCode.Escape);
                    yield return PanelKey(KeyCode.PageDown);
                    yield return PanelKey(KeyCode.RightArrow);
                    yield return PanelEvent(EventType.ScrollWheel, Pixel(grid), 1);
                }
                else
                {
                    Expect(phase == "restore" && PlayerPrefs.HasKey("Browser.Location"), "persisted browser location");
                    yield return ClickPanel(LibraryControl);
                }

                Expect(deck.DefaultScene == home.Key && deck.IsFavorite(home) && deck.IsFavorite(story) &&
                    deck.FavoriteOrder(home) >= 0 && deck.FavoriteOrder(home) < deck.FavoriteOrder(story), "favorites and order");
                var filtered = library.Scenes.Where(s => !s.Scenario && s.School == 4 && s.Matches("1"))
                    .OrderByDescending(s => s.Id).ToArray();
                int columns = deck.BrowserColumns;
                float pitch = deck.BrowserTile(columns, 0).y - deck.BrowserTile(0, 0).y;
                int focus = Mathf.Max(1, (int)(grid.height / pitch)) * columns + 1;
                Expect(deck.HasSchoolView && deck.Listed.SequenceEqual(filtered) && deck.FocusIndex == focus &&
                    focus < filtered.Length && deck.BrowserFocus == filtered[focus].Key &&
                    deck.AnchorIndex == columns && deck.ScrollAnchor == filtered[columns].Key &&
                    Mathf.Abs(deck.ListOffset - pitch - 100f / 3) < .1f && deck.AnchorOffset > 0,
                    "query, scope, school, sort, selection and fractional scroll anchor " + phase);
                Debug.Log($"PROBE_BROWSER_LOCATION phase={phase} query={deck.Search} focus={deck.BrowserFocus} active={deck.FocusIndex} anchor={deck.ScrollAnchor} first={deck.AnchorIndex} offset={Mathf.RoundToInt(deck.AnchorOffset * 1000)} scroll={Mathf.RoundToInt(deck.ListOffset * 100)}");
                if (phase == "restore") Expect(deck.SavedLocationMatches(), "saved view restored before another close");
                yield return Capture("list-location-" + phase);
                yield return ClickPanel(close);
                Expect(deck.SavedLocationMatches(), "closing persists the view");
                if (phase == "write") yield break;

                yield return Favorites();
                yield return ClickPanel(Pixel(Deck.ScopeTab((int)SceneScope.Home)));
                yield return SearchFor("10088");
                Expect(deck.Listed.Length == 1 && deck.Listed[0] == home, "only home favorite");
                yield return ClickPanel(TileControl(0, true));
                yield return ClickPanel(close);
                yield return Pin();
                yield return OpenScope(SceneScope.Scenario);
                yield return SearchFor("9000200001");
                yield return ClickPanel(TileControl(0));
                yield return Ready();
                Expect(current.Info == story && deck.DefaultScene == null && !deck.IsFavorite(home), "clear default and home favorite");
                yield break;
            }

            var before = LoadedBundles();
            var voice = current.Audio.Voice;
            yield return Pin();
            Expect(deck.DefaultScene == home.Key && current.Audio.Voice == voice, "set default without changing voice");
            yield return Capture("list-default");
            yield return Pin();
            Expect(deck.DefaultScene == null, "clear default");
            yield return ClickPanel(LibraryControl);
            Expect(deck.Expanded && SameScenes(deck.Listed, library.Scenes) && voice == current.Audio.Voice, "open all without changing voice");
            if (!deck.Expanded) yield break;
            yield return ClickPanel(Pixel(Deck.ScopeTab((int)SceneScope.Home)));
            Expect(SameScenes(deck.Listed, library.Scenes.Where(s => !s.Scenario)), "home list");
            yield return Capture("list-open");
            yield return ClickPanel(Pixel(new Vector2(Deck.QueryBox.x + 23, Deck.QueryBox.center.y)));
            Expect(deck.Typing, "search icon focus");
            yield return PanelKey(KeyCode.Tab);
            Expect(deck.Expanded && deck.Visible && !deck.Typing, "tab stays in selector");
            bool mutedBefore = mute;
            yield return ClickPanel(Pixel(Deck.QueryBox));
            yield return PanelKey(KeyCode.M,'m');
            Expect(mute == mutedBefore && deck.Search == "m" && deck.Typing, "type m without muting scene browser");
            yield return ClickPanel(clear);
            yield return SearchFor("10088");
            Expect(deck.Listed.Length == 1 && deck.Listed[0] == home, "ID result");
            yield return Capture("list-search");
            yield return ClickPanel(TileControl(0, true));
            Expect(deck.IsFavorite(home) && deck.Expanded && !deck.Typing && current.Info == home, "star without scene change");
            yield return ClickPanel(clear);
            Expect(SameScenes(deck.Listed, library.Scenes.Where(s => !s.Scenario)) && deck.Search == "", "clear search");
            yield return ClickPanel(onlySaved);
            Expect(deck.Listed.Length == 1 && deck.Listed[0] == home, "only favorite");
            yield return Capture("list-favorites");
            yield return ClickPanel(Pixel(Deck.BrowserRefresh));
            double end = Time.realtimeSinceStartupAsDouble + 30;
            while (deck.Refreshing && Time.realtimeSinceStartupAsDouble < end) yield return null;
            yield return new WaitForEndOfFrame();
            Expect(!deck.Refreshing && deck.Notice.EndsWith("0") && deck.Listed.Length == 1 &&
                deck.Listed[0] == home && deck.BrowserFavorites, "refresh preserves favorite filter and identity");
            yield return Capture("list-refresh");
            yield return PanelKey(KeyCode.F, modifiers: EventModifiers.Control);
            yield return PanelKey(KeyCode.None, '1');
            Expect(deck.Typing && deck.Search == "1" && deck.Listed.Length == 1, "find while refresh notice visible");
            yield return Capture("list-refresh-search");
            yield return ClickPanel(clear);
            yield return ClickPanel(TileControl(0, true));
            Expect(deck.Expanded && !deck.IsFavorite(home) && deck.Listed.Length == 0, "remove last favorite");
            yield return Capture("list-empty");
            yield return ClickPanel(random);
            Expect(deck.Expanded && pending == null && current.Info == home, "empty random stays");
            yield return ClickPanel(reset);
            yield return ClickPanel(Pixel(Deck.ScopeTab((int)SceneScope.Home)));
            var schoolBox = Deck.FilterBox(1);
            Expect(schoolBox.xMin >= Deck.BrowserSaved.xMax + 8, "gap between favorites and school");
            yield return ClickPanel(Pixel(new Vector2(schoolBox.x + 4, schoolBox.center.y)));
            Expect(!deck.BrowserFavorites && deck.OpenFilter == 1, "school edge does not toggle favorites");
            yield return PanelKey(KeyCode.Escape);
            yield return Choose(1, 4);
            Expect(SameScenes(deck.Listed, library.Scenes.Where(s => !s.Scenario && s.School == 4)), "school id 4");
            yield return SearchFor("1");
            yield return PanelKey(KeyCode.Escape);
            yield return PanelEvent(EventType.ScrollWheel,Pixel(grid),8);
            float offset = deck.BrowserScroll;
            int targetRow = Mathf.CeilToInt(offset/(deck.BrowserTile(deck.BrowserColumns,0).y-deck.BrowserTile(0,0).y));
            int tileIndex = targetRow*deck.BrowserColumns;
            var marked = deck.Listed[tileIndex];
            Expect(offset > 0 && marked.School == 4 && !deck.IsFavorite(marked),"school results scroll");
            yield return ClickPanel(TileControl(tileIndex,true));
            Expect(deck.Expanded && deck.IsFavorite(marked) && deck.BrowserFocus == marked.Key && pending == null,
                "save filtered card without opening it");
            yield return PanelKey(KeyCode.Escape);
            yield return ClickPanel(LibraryControl);
            Expect(deck.BrowserFocus == marked.Key && deck.BrowserScroll == offset && deck.Search == "1" &&
                deck.Listed.All(s => s.School == 4 && s.Matches("1")) && deck.IsFavorite(marked), "restore filtered library");
            yield return Capture("school-resume");
            Debug.Log($"PROBE_LIBRARY_RETURN search={deck.Search} focus={deck.BrowserFocus} offset={offset}/{deck.BrowserScroll} muted={mute}");
            yield return ClickPanel(TileControl(tileIndex,true));
            yield return ClickPanel(clear);
            yield return Choose(2, 21);
            Expect(deck.Listed.Length == 12 && deck.Listed.All(s => s.School == 4 && s.Club == 21), "club id 21");
            yield return Capture("list-club");
            yield return ClickPanel(reset);
            yield return ClickPanel(Pixel(Deck.ScopeTab((int)SceneScope.Home)));
            yield return ClickPanel(Pixel(Deck.FilterBox(2)));
            Expect(deck.OpenFilter == 2, "club dropdown opens");
            if (deck.OpenFilter != 2) yield break;
            yield return Capture("list-dropdown");
            var choices = deck.FilterOptions;
            yield return Drag(choices.center + Vector2.up * 50, choices.center - Vector2.up * 50);
            Expect(deck.OpenFilter == 2 && deck.OptionsOffset > 60, "drag dropdown without selection");
            yield return Drag(new Vector2(choices.xMax - 3, choices.yMax - 16), new Vector2(choices.xMax - 3, choices.y - 10));
            Expect(deck.OptionsOffset == 0 && deck.OpenFilter == 2, "dropdown thumb");
            yield return PanelKey(KeyCode.Escape);
            Expect(deck.OpenFilter == 0 && deck.Expanded, "escape closes only dropdown");
            var star = TileControl(0, true);
            yield return PanelEvent(EventType.MouseDown, star);
            OnApplicationFocus(false);
            yield return PanelEvent(EventType.MouseUp, star);
            Expect(!deck.IsFavorite(library.Scenes[0]) && pending == null, "lost focus cancels star press");
            var edge = Deck.TileFavorite(deck.BrowserTile(1,deck.BrowserScroll));
            var boundary = Deck.BrowserList.position + new Vector2(edge.x,edge.center.y);
            var focusBefore = deck.BrowserFocus;
            var candidate = deck.Listed[1];
            bool wasSaved = deck.IsFavorite(candidate);
            foreach (float dx in new[] { 1.5f,-1.5f })
            {
                yield return PanelEvent(EventType.MouseDown,Pixel(boundary+Vector2.right*dx));
                yield return PanelEvent(EventType.MouseUp,Pixel(boundary-Vector2.right*dx));
                Expect(deck.Expanded && pending == null && current.Info == home && deck.BrowserFocus == focusBefore &&
                    deck.IsFavorite(candidate) == wasSaved, "crossing favorite edge cancels selection " + dx);
            }
            Debug.Log($"PROBE_FAVORITE_EDGE focus={focusBefore} scene={candidate.Key} saved={wasSaved}");
            yield return Drag(new Vector2(grid.center.x, grid.yMax - 16), new Vector2(grid.center.x, grid.y + 14));
            Expect(deck.ListOffset > 200 && deck.Expanded && pending == null, "scroll cards without selecting");
            yield return Capture("list-scrolled");
            yield return Drag(new Vector2(grid.xMax - 4, grid.yMax - 16), new Vector2(grid.xMax - 4, grid.y - 12));
            Expect(deck.ListOffset < 20 && current.Info == home, "drag grid thumb to top");
            yield return ClickPanel(reset);
            yield return ClickPanel(Pixel(Deck.ScopeTab((int)SceneScope.Home)));
            yield return SearchFor("カヨコ（ドレス）");
            Expect(deck.Listed.Length == 1 && deck.Listed[0] == home, "Japanese query under Chinese UI");
            yield return Capture("list-cross-search");
            yield return ClickPanel(clear);
            yield return SearchFor("10005");
            Expect(deck.Listed.Length == 2, "duplicate names retained");
            yield return PanelKey(KeyCode.Escape);
            Expect(deck.Expanded && !deck.Typing && deck.Search == "10005", "escape releases search focus");
            yield return PanelKey(KeyCode.Escape);
            Expect(!deck.Expanded && current.Info == home && !current.Pointer.Dragging && !skipPrompt, "escape closes list");
            yield return ClickPanel(LibraryControl);
            Expect(deck.Search == "10005" && deck.Listed.Length == 2, "reopen keeps search");
            yield return ClickPanel(close);

            foreach (var code in new[] { "zh", "zh-TW", "ja", "en" })
            {
                bool changed = deck.Strings.Locale != code;
                Expect(deck.ChangeLanguage(library, code) && (!changed || string.IsNullOrEmpty(deck.Notice)), "selector language and toast " + code);
                foreach (bool scenario in new[] { false, true })
                {
                    yield return OpenScope(scenario ? SceneScope.Scenario : SceneScope.Home);
                    string group = scenario ? "story" : "home";
                    yield return Capture("list-" + group + "-" + code);
                    if (!scenario)
                    {
                        var labels = code switch
                        {
                            "zh-TW" => new[] { "重新整理", "匯入場景", "顯示觀看時長", "關閉" },
                            "ja" => new[] { "更新", "シーンの読込", "視聴時間", "閉じる" },
                            "en" => new[] { "Refresh library", "Import scene", "Show viewing time", "Close" },
                            _ => new[] { "刷新场景", "导入场景", "显示观看时长", "关闭" }
                        };
                        testHover = Pixel(Deck.BrowserRefresh);
                        yield return new WaitForSecondsRealtime(.16f);
                        yield return Capture("list-tip-wait-" + code);
                        yield return Tip(Pixel(Deck.BrowserRefresh), "Refresh", labels[0]);
                        yield return Tip(Pixel(Deck.BrowserImport), "Import", labels[1]);
                        yield return Tip(duration, "Duration", labels[2]);
                        yield return Tip(close, "Close", labels[3]);
                        testHover = Pixel(grid);
                        yield return null;
                        yield return Capture("list-tip-clear-" + code);
                        Expect(deck.HoverKey == null, "selector tooltip clears on exit");
                        testHover = null;
                        bool old = deck.DurationShown;
                        yield return ClickPanel(duration);
                        Expect(deck.DurationShown != old && deck.Expanded && pending == null, "watch time toggle");
                        yield return ClickPanel(duration);
                    }
                    var entries = deck.Listed;
                    Expect(SameScenes(entries, library.Scenes.Where(s => s.Scenario == scenario)) && deck.Search == "", "reopen " + group);
                    yield return Choose(3, 1);
                    var comparer = System.StringComparer.Create(System.Globalization.CultureInfo.GetCultureInfo(code == "zh" ? "zh-CN" : code), true);
                    Expect(deck.Listed.SequenceEqual(entries.OrderBy(s => s.NameFor(code), comparer)), "name order " + group + code);
                    Debug.Log($"PROBE_SORT {group} {code} count={deck.Listed.Length} first={deck.Listed.First().Key} last={deck.Listed.Last().Key}");
                    yield return Capture("list-sorted-" + group + "-" + code);
                    yield return Choose(3, 2);
                    Expect(deck.Listed.SequenceEqual(entries.OrderByDescending(s => s.NameFor(code), comparer)), "reverse name order " + group + code);
                    if (scenario)
                    {
                        var school = Pixel(Deck.FilterBox(1));
                        yield return ClickPanel(school);
                        testHover = school;
                        yield return null;
                        yield return new WaitForEndOfFrame();
                        Expect(deck.OpenFilter == 0 && deck.HoverKey == null && deck.Listed.All(s => s.Scenario),
                            "no school filter in story");
                        testHover = null;
                    }
                    yield return ClickPanel(close);
                    Expect(!deck.Expanded && !deck.SelectorLoaded && before.SetEquals(LoadedBundles()), "release " + group);
                }
            }
            yield return OpenScope(SceneScope.Scenario);
            yield return SearchFor("Vol.EX Chapter 3 21");
            Expect(deck.Listed.Length == 4 && deck.Listed.All(s => s.Id >= 9000200001 && s.Id <= 9000200004),
                "four stories with the same name");
            yield return ClickPanel(clear);
            yield return SearchFor("9000200001");
            Expect(deck.Listed.Length == 1 && deck.Listed[0] == story, "long ID");
            yield return ClickPanel(TileControl(0, true));
            Expect(deck.IsFavorite(story), "story favorite");
            yield return ClickPanel(TileControl(0));
            yield return Ready();
            Expect(current.Info == story && !deck.Expanded, "selected story");
            yield return Favorites();
            Expect(deck.Listed.Length == 1 && deck.Listed[0] == story, "story shortcut");
            yield return ClickPanel(TileControl(0, true));
            yield return ClickPanel(close);
            Expect(!deck.IsFavorite(story) && !deck.Expanded, "story unstar");
        }
    }
}
#endif
