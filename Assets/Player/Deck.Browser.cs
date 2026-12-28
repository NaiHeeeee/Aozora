// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Linq;
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        [Serializable]
        sealed class LibraryPosition
        {
            public string root, query, focus, anchor;
            public SceneScope scope;
            public int school, club, sort, first, active;
            public float offset;
            public bool favorites, duration;
        }

        const string LibraryPrefs = "Browser.Location";
        const string BrowserSearch = "scene-query";
        LibraryPosition place = new();
        int previousColumns;
        float previousPitch, previousHeight;
        bool revealFocus;
        internal string BrowserFocus => place.focus;
        internal string BrowserQuery => filter;
        internal int BrowserCount => results?.Length ?? 0;
        internal float BrowserScroll => scroll;
        internal bool BrowserFavorites => favoritesOnly;
        internal static Rect BrowserBox => Center(UiWidth/2,UiHeight/2,
            Mathf.Min(UiWidth-44,Mathf.Max(UiWidth*.86f,776)), Mathf.Min(UiHeight-36,Mathf.Max(UiHeight*.84f,594)));
        internal static Rect BrowserRefresh => Center(BrowserBox.x+41,BrowserBox.yMax-37,40);
        internal static Rect BrowserImport => Center(BrowserBox.x+85,BrowserBox.yMax-37,40);
        internal static Rect BrowserTime => Center(BrowserBox.x+129,BrowserBox.yMax-37,40);
        internal static Rect BrowserUpdates => Center(BrowserBox.x+227,BrowserBox.yMax-37,126,41);
        internal static Rect BrowserOffline => BrowserBox.width<888
            ? Center(BrowserBox.x+328,BrowserBox.yMax-37,42)
            : Center(BrowserBox.x+361,BrowserBox.yMax-37,114,41);
        internal static Rect BrowserClose => Center(BrowserBox.xMax-39,BrowserBox.y+41,42);
        internal static Rect BrowserClear => Center(BrowserBox.xMax-238,BrowserBox.yMax-37,141,41);
        internal static Rect BrowserRandom => Center(BrowserBox.xMax-89,BrowserBox.yMax-37,132,41);
        internal static Rect QueryBox
        {
            get
            {
                var box = BrowserBox;
                return new Rect(box.xMax - Mathf.Min(584, box.width * .47f) - 76, box.y + 19, Mathf.Min(584, box.width * .47f), 44);
            }
        }
        internal static Rect BrowserList
        {
            get
            {
                var box = BrowserBox;
                return new Rect(box.x + 23, box.y + 142, box.width - 48, box.height - 212);
            }
        }
        internal int BrowserColumns => place.scope == SceneScope.Scenario
            ? Mathf.Clamp(Mathf.RoundToInt((BrowserList.width - 4) / 272), 3, 6)
            : Mathf.Clamp(Mathf.FloorToInt((BrowserList.width - 4) / 169), 4, 8);
        float BrowserStride => (BrowserList.width - 4) / BrowserColumns;
        float RowHeight
        {
            get
            {
                if (place.scope == SceneScope.Scenario) return (BrowserStride - 14) * 9 / 16 + 61;
                float available = BrowserList.height;
                float projected = Mathf.Clamp(BrowserStride * .85f,125,167) + 62;
                return available / Mathf.Max(2,Mathf.RoundToInt(available / projected));
            }
        }
        internal Rect BrowserTile(int i, float offset) =>
            new Rect(i % BrowserColumns * BrowserStride + 2, i / BrowserColumns * RowHeight + 3 - offset, BrowserStride - 14, RowHeight - 14);
        internal static Rect TileFavorite(Rect tile) => new Rect(tile.xMax-45,tile.y+7,38,38);
        internal static Rect TileUpdate(Rect tile) => new Rect(tile.xMax-37,tile.yMax-34,32,32);
        static float ScopeStep => Mathf.Clamp(BrowserBox.width*.089f,82,98);
        internal static Rect ScopeTab(int i)
        {
            var box = BrowserBox;
            return new Rect(box.x+24+i*ScopeStep,box.y+87,ScopeStep-5,38);
        }

        internal static Rect BrowserSaved => new Rect(ScopeTab(2).xMax+10,BrowserBox.y+87,116,38);

        void LoadBrowser(Library library)
        {
            if (place.root == library.Root) return;
            var next = new LibraryPosition { root = library.Root };
            if (remember && PlayerPrefs.HasKey(LibraryPrefs))
            {
                try
                {
                    var saved = JsonUtility.FromJson<LibraryPosition>(PlayerPrefs.GetString(LibraryPrefs));
                    if (saved != null && saved.root == next.root && (uint)saved.scope <= 2 &&
                        (saved.query?.Length ?? 0) <= 100 && float.IsFinite(saved.offset)) next = saved;
                }
                catch (ArgumentException) { /* An unreadable view preference must not prevent opening the library. */ }
            }
            place = next;
            filter = place.query ?? "";
            favoritesOnly = place.favorites;
            showTime = place.duration;
            schoolId = Mathf.Max(place.school, 0);
            clubId = Mathf.Max(place.club, 0);
            sortMode = Mathf.Clamp(place.sort, 0, place.scope == SceneScope.Home ? 6 : 4);
            InvalidateBrowser();
        }

        internal void SaveBrowser()
        {
            if (place.root == null) return;
            place.query = filter;
            place.favorites = favoritesOnly;
            place.duration = showTime;
            place.school = schoolId;
            place.club = clubId;
            place.sort = sortMode;
            if (remember) PlayerPrefs.SetString(LibraryPrefs, JsonUtility.ToJson(place));
        }

        void OpenBrowser(SceneInfo current, bool favorites)
        {
            if (favorites)
            {
                ClearBrowser();
                favoritesOnly = true;
            }
            place.focus ??= current?.Key;
            revealFocus = place.anchor == null;
            InvalidateBrowser();
        }

        void InvalidateBrowser()
        {
            StopSelectorDrag();
            dropdown = 0;
            previousColumns = 0;
            results = null;
        }

        void ResetResults()
        {
            place.focus = place.anchor = null;
            place.first = place.active = 0;
            place.offset = scroll = 0;
            revealFocus = false;
            InvalidateBrowser();
        }

        void ClearBrowser()
        {
            place.scope = SceneScope.All;
            schoolId = clubId = sortMode = 0;
            favoritesOnly = false;
            filter = "";
            ResetResults();
        }

        void BuildResults(Library library, int columns, float pitch)
        {
            if (results == null)
            {
                results = SceneSearch.Filter(library, place.scope, filter, Strings.Locale,
                    favoritesOnly ? IsFavorite : null, schoolId, clubId, sortMode);
                place.active = SceneSearch.Locate(results, place.focus, place.active);
                place.focus = place.active < 0 ? null : results[place.active].Key;
            }
            if (previousColumns == columns && previousPitch == pitch && previousHeight == BrowserList.height) return;
            int first = SceneSearch.Locate(results, place.anchor, place.first);
            if (previousColumns > 0 && place.active >= 0)
            {
                float top = place.active / previousColumns * previousPitch;
                if (top >= scroll && top + previousPitch <= scroll + previousHeight) revealFocus = true;
            }
            scroll = first < 0 ? 0 : (first / columns + Mathf.Clamp01(place.offset)) * pitch;
            previousHeight = BrowserList.height;
            previousColumns = columns;
            previousPitch = pitch;
            gridMotion.Stop();
        }

        SceneInfo BrowseKeys(Rect view, int columns, float pitch)
        {
            var e = Event.current;
            if (dropdown != 0 || e.type != EventType.KeyDown || !string.IsNullOrEmpty(Input.compositionString)) return null;
            if (e.keyCode == KeyCode.F && e.control)
            {
                GUI.FocusControl(BrowserSearch);
                Typing = true;
                e.Use();
                return null;
            }
            if (results.Length == 0) return null;
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
            {
                e.Use();
                return results[place.active];
            }
            if (Typing && e.keyCode != KeyCode.DownArrow) return null;
            int step = Mathf.Max(1, (int)(view.height / pitch)) * columns;
            int next = e.keyCode switch
            {
                KeyCode.UpArrow => place.active - columns,
                KeyCode.DownArrow => place.active + (Typing ? 0 : columns),
                KeyCode.LeftArrow => place.active - 1,
                KeyCode.RightArrow => place.active + 1,
                KeyCode.Home => 0,
                KeyCode.End => results.Length - 1,
                KeyCode.PageUp => place.active - step,
                KeyCode.PageDown => place.active + step,
                _ => -1
            };
            if (next == -1 && e.keyCode != KeyCode.LeftArrow && e.keyCode != KeyCode.UpArrow && e.keyCode != KeyCode.PageUp) return null;
            GUI.FocusControl(null);
            Typing = false;
            place.active = Mathf.Clamp(next, 0, results.Length - 1);
            place.focus = results[place.active].Key;
            revealFocus = true;
            e.Use();
            return null;
        }

        void SearchLibrary()
        {
            var box = QueryBox;
            var e = Event.current;
            if (e.type == EventType.MouseDown && !Over(box)) GUI.FocusControl(null);
            Paint(Grow(box,1),Rule,11);
            Paint(box, new Color32(241,249,255,255),10);
            UiArt.Draw(Center(box.x+23,box.center.y,28),UiIcon.Search);
            if (selectorField == null)
            {
                selectorField = new GUIStyle(field) { fontSize = 16, padding = new RectOffset(44, 2, 0, 0) };
                selectorField.normal.textColor = selectorField.focused.textColor = InkBlue.gamma;
            }
            GUI.SetNextControlName(BrowserSearch);
            string input = GUI.TextField(new Rect(box.x, box.y, box.width - 46, box.height), filter, 100, selectorField);
            Typing = GUI.GetNameOfFocusedControl() == BrowserSearch;
            if (Typing && e.type == EventType.Repaint)
                GUI.DrawTexture(box, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, Accent, 1, 13);
            if (input.Length == 0)
            {
                if (!Typing) Type(new Rect(box.x + 43, box.y, box.width - 58, box.height),
                    ShortcutLabel("搜索名称、别名或编号", "搜尋名稱、別名或編號", "Name, alias or ID", "名前・別名・ID で検索"), 14, Subtle);
            }
            else if (ToolButton(Center(box.xMax-22,box.center.y,36),UiIcon.Clear,
                ShortcutLabel("清空搜索","清空搜尋","Clear search","検索をクリア"),size:16))
            {
                input = "";
                GUI.FocusControl(BrowserSearch);
                Typing = true;
            }
            if (input != filter)
            {
                filter = input;
                ResetResults();
            }
        }

        void ScopeControl(SceneScope scope, string title)
        {
            var box = ScopeTab((int)scope);
            int id = GUIUtility.GetControlID(FocusType.Keyboard,box);
            bool on = place.scope == scope;
            if (on || Hovered(box,id)) Cut(Grow(box,2), on ? Ocean : Frost);
            if (on) Paint(Center(box.center.x,box.yMax-3,30,3),Lemon,1.5f);
            var label = Grow(box,-3);
            if (box.width >= 89)
            {
                var icon = scope == SceneScope.All ? UiIcon.Library : scope == SceneScope.Home ? UiIcon.Home : UiIcon.Story;
                UiArt.Draw(Center(box.x+18,box.center.y,25),icon,tint:on ? Color.white : null);
                label.xMin += 28;
            }
            Headline(label,title,15,on ? Color.white : Subtle,TextAnchor.MiddleCenter);
            if (Press(id,box,null,false,dark:on) && !on)
            {
                place.scope = scope;
                if (sortMode > 4 && scope != SceneScope.Home) sortMode = 0;
                ResetResults();
            }
        }

        static Rect Choice(int kind)
        {
            var box = BrowserBox;
            const int gap = 8;
            float width = Mathf.Min(201,Mathf.Floor((box.xMax - 24 - BrowserSaved.xMax - 16 - 2*gap)/3));
            return new Rect(box.xMax-24-width-(3-kind)*(width+gap),box.y+87,width,38);
        }

        static readonly string[] SortLabels = { "默认排序", "名称升序", "名称降序", "编号升序", "编号降序", "学校", "社团" };

        string ChoiceName(int kind, int id)
        {
            if (kind == 3) return Strings.Get("Sort", SortKeys[id], SortLabels[id]);
            if (id != 0) return Category(kind == 1, id);
            return kind == 1 ? ShortcutLabel("全部学校", "全部學校", "School", "学園") :
                ShortcutLabel("全部社团", "全部社團", "Club", "部活");
        }

        void ChooseFilter(Library library, int kind)
        {
            var box = Choice(kind);
            int id = kind == 1 ? schoolId : kind == 2 ? clubId : sortMode;
            bool selected = dropdown == kind || id != 0;
            Paint(box, selected ? Ice : Over(box) ? Rule : Frost, 10);
            string title = ChoiceName(kind,id);
            PanelText(new Rect(box.x+9,box.y,box.width-40,box.height),title,15,selected ? Accent : InkBlue,true);
            UiArt.Draw(Center(box.xMax-17,box.center.y,23),UiIcon.Filter);
            if (!Press(box,title)) return;
            StopSelectorDrag();
            dropdown = dropdown == kind ? 0 : kind;
            if (dropdown == 0) return;
            options = kind == 3 ? Enumerable.Range(0, place.scope == SceneScope.Home ? 7 : 5).ToArray() :
                library.Scenes.Where(s => !s.Scenario && (kind == 1 || schoolId == 0 || schoolId == s.School))
                    .Select(s => kind == 1 ? s.School : s.Club).Append(0).Distinct().OrderBy(n => n).ToArray();
            optionScroll = Mathf.Max(0, Array.IndexOf(options, id) * 38 - 76);
        }

        Rect BrowserChoices
        {
            get
            {
                var anchor = Choice(dropdown);
                return new Rect(anchor.xMax-268,anchor.yMax+6,268,16+Mathf.Min(options.Length,7)*38);
            }
        }

        void OpenChoices()
        {
            var box = BrowserChoices;
            Surface(box, Color.white);
            var viewport = Grow(box,-8);
            var rail = new Rect(viewport.xMax-6, viewport.y, 6, viewport.height);
            var thumb = optionMotion.Move(viewport, rail, options.Length * 38, ref optionScroll, false);
            int kind = dropdown;
            int selected = kind == 1 ? schoolId : kind == 2 ? clubId : sortMode;
            GUI.BeginGroup(viewport);
            for (int i = 0; i < options.Length; i++)
            {
                var row = new Rect(0, i * 38 - optionScroll, viewport.width-9, 36);
                if (row.yMax <= 0 || row.y > viewport.height) continue;
                int id = options[i];
                if (selected == id || Over(row)) Paint(row, selected == id ? Ice : Frost, 9);
                PanelText(new Rect(10,row.y,row.width-39,row.height),ChoiceName(kind,id),15,selected == id ? Accent : InkBlue);
                if (selected == id) UiArt.Draw(Center(row.xMax-17,row.center.y,24),UiIcon.Check);
                row.position += viewport.position;
                if (!optionMotion.Clicked(row)) continue;
                ButtonPressed?.Invoke(false);
                if (kind == 1) { schoolId = id; clubId = 0; }
                else if (kind == 2) clubId = id;
                else sortMode = id;
                ResetResults();
                break;
            }
            GUI.EndGroup();
            DrawScrollbar(rail, thumb);
        }

        void PaintTile(SceneInfo scene, Rect tile, Rect heart, bool current, bool focus)
        {
            bool over = Over(tile) && dropdown == 0;
            var photo = thumbnails.Get(scene);
            if (!photo && !scene.Scenario) photo = thumbnails.GetIcon(scene);
            var hero = new Rect(tile.x,tile.y,tile.width,tile.height - (place.scope == SceneScope.Scenario ? 47 : 60));
            Paint(new Rect(tile.x,tile.y+2,tile.width,tile.height),Lift,10);
            Paint(Grow(tile,1),current ? CyanEdge : Rule,10);
            Paint(tile,current ? Ocean : Color.white,9);
            Paint(hero,Ice,9);
            if (photo)
            {
                var mode = scene.Scenario ? ScaleMode.ScaleToFit : ScaleMode.ScaleAndCrop;
                GUI.DrawTexture(hero,photo,mode,true,0,Color.white,0,9);
            }
            else UiArt.Draw(Center(hero.center.x,hero.center.y,39),scene.Scenario ? UiIcon.Story : UiIcon.Picture);
            if (focus || over)
                GUI.DrawTexture(Grow(tile, 2), Texture2D.whiteTexture, ScaleMode.StretchToFill, true,
                    0, focus ? new Color32(0,139,194,255) : CyanEdge, 3, 10);
            if (current)
            {
                var badge = new Rect(tile.x + 9, tile.y + 10, 30, 30);
                Cut(badge, Lemon);
                UiArt.Draw(Grow(badge,-3),UiIcon.Play,tint:SunInk);
            }
            bool saved = IsFavorite(scene);
            bool hot = Over(heart) && dropdown == 0;
            Paint(heart,hot ? Ice : Color.white,19);
            UiArt.Draw(Grow(heart,hot ? -4 : -5),saved ? UiIcon.Heart : UiIcon.HeartOff);
            var update = TileUpdate(tile);
            bool hoverUpdate = Over(update) && dropdown == 0;
            if (hoverUpdate || current) Paint(Grow(update,-2),hoverUpdate ? Ice : Color.white,14);
            UiArt.Draw(Grow(update,hoverUpdate ? -3 : -5),UiIcon.Download);
            if (notifications.Contains(scene.Key)) UpdateDot(update.xMax-3, update.y+3);
            var label = new Rect(tile.x+9,hero.yMax+1,tile.width-45,tile.yMax-hero.yMax-21);
            PanelText(label,scene.NameFor(Strings.Locale),16,current ? Color.white : InkBlue,true);
            label.y = tile.yMax-21;
            label.height = 18;
            string subtitle = scene.Scenario ? StoryTitle + "  ·  " + scene.Id : scene.School > 0 ? Category(true, scene.School) : HomeTitle;
            if (showTime)
            {
                int mins = (int)(SceneSeconds(scene) / 60);
                Type(new Rect(label.xMax-51,label.y,51,label.height),(mins/60)+":"+(mins%60).ToString("D2"),
                    12,current ? Sky : Subtle,false,TextAnchor.MiddleRight);
                label.width -= 54;
            }
            Type(label, subtitle, 12,current ? Sky : Subtle);
        }

        SceneInfo SceneTiles(SceneInfo current)
        {
            var view = BrowserList;
            float pitch = RowHeight;
            int n = BrowserColumns;
            var chosen = BrowseKeys(view, n, pitch);
            var rail = new Rect(view.xMax-7, view.y + 2, 7, view.height - 6);
            float total = (results.Length + n - 1) / n * pitch;
            if (revealFocus && place.active >= 0)
            {
                float top = (place.active / n) * pitch;
                scroll = Mathf.Clamp(scroll, Mathf.Max(0,top + pitch - view.height), top);
                gridMotion.Stop();
            }
            revealFocus = false;
            if (results.Length == 0)
            {
                UiArt.Draw(Center(view.center.x,view.center.y-55,54),favoritesOnly ? UiIcon.HeartOff : UiIcon.Search);
                Type(Center(view.center.x, view.center.y - 7, view.width - 12, 36),
                    favoritesOnly ? ShortcutLabel("没有匹配的收藏", "沒有相符的收藏", "No matching favorites", "一致するお気に入りはありません") :
                    ShortcutLabel("没有匹配的场景", "沒有相符的場景", "No matching scenes", "一致するシーンはありません"),
                    18, InkBlue, true, TextAnchor.MiddleCenter);
                if (dropdown == 0 && Chip(Center(view.center.x, view.center.y + 49, 184, 42), ClearTitle, UiIcon.Clear, primary:true)) ClearBrowser();
                return null;
            }
            var thumb = gridMotion.Move(view, rail, total, ref scroll, false, dropdown == 0);
            int begin = Mathf.Clamp(Mathf.FloorToInt(scroll / pitch),0,(results.Length-1)/n) * n;
            if (place.first != begin || place.anchor == null || place.anchor != results[begin].Key)
            {
                place.first = begin;
                place.anchor = results[begin].Key;
            }
            place.offset = scroll / pitch - begin / n;
            var items = results;
#if !LUMA_PORTABLE
            var matrix = GUI.matrix;
#endif
            GUI.BeginGroup(view);
            for (int i = begin; i < items.Length; i++)
            {
                Rect tile = BrowserTile(i, scroll);
                if (tile.y >= view.height) break;
                var heart = TileFavorite(tile);
                var scene = items[i];
                if (Event.current.type == EventType.Repaint)
                    PaintTile(scene, tile, heart, scene.Key == current.Key, i == place.active);
                if (dropdown != 0) continue;
                tile.position += view.position;
                heart.position += view.position;
                if (!gridMotion.Clicked(tile) || gridMotion.Crossed(heart) || gridMotion.Crossed(TileUpdate(tile))) continue;
                ButtonPressed?.Invoke(false);
                place.focus = scene.Key;
                place.active = i;
                if (gridMotion.Clicked(heart))
                {
                    Favorite(scene);
                    if (favoritesOnly) InvalidateBrowser();
                }
                else if (gridMotion.Clicked(TileUpdate(tile))) OpenResources(scene.Key);
                else chosen = scene;
            }
            GUI.EndGroup();
#if !LUMA_PORTABLE
            if (PanelInput.HasValue) SetPanelMatrix(matrix);
#endif
            DrawScrollbar(rail, thumb);
            return chosen;
        }

        string ClearTitle => ShortcutLabel("清除筛选", "清除篩選", "Clear filters", "絞り込みを解除");
        void DrawBrowser(Library library, Stage stage, Action<SceneInfo> select)
        {
            BeginSurface();
            var box = BrowserBox;
            var item = stage.Info;
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                if (dropdown != 0 && !Over(BrowserChoices) && !Over(Choice(dropdown)))
                {
                    dropdown = 0;
                    optionMotion.Stop();
                    e.Use();
                }
                else if (!Over(box))
                {
                    e.Use();
                    GUI.FocusControl(null);
                    ShowList(item);
                    return;
                }
            }
            thumbnails ??= new Thumbnails(library);
            Paint(BoundsUI, Dim);
            Surface(box, PaperWhite, 23);
            float left = box.x + 24;
            Ribbon(box,LibraryTitle,211);
            SearchLibrary();
            bool close = ToolButton(BrowserClose,UiIcon.Close,DismissTitle,size:20, back:true);
            ScopeControl(SceneScope.All, ShortcutLabel("全部", "全部", "All", "すべて"));
            ScopeControl(SceneScope.Home, HomeTitle);
            ScopeControl(SceneScope.Scenario, StoryTitle);
            if (Chip(BrowserSaved,FavoritesTitle,favoritesOnly ? UiIcon.Heart : UiIcon.HeartOff,favoritesOnly))
            {
                favoritesOnly = !favoritesOnly;
                ResetResults();
            }
            if (place.scope == SceneScope.Home) { ChooseFilter(library, 1); ChooseFilter(library, 2); }
            ChooseFilter(library, 3);
            Paint(new Rect(box.x+18,box.y+133,box.width-36,1),Rule);
            float footer = box.yMax - 37;
            BuildResults(library, BrowserColumns, RowHeight);
            int count = results.Length;
            if (ToolButton(BrowserRefresh,UiIcon.Refresh, ShortcutLabel("刷新场景", "重新整理", "Refresh library", "更新"), Refreshing))
                RefreshIndex(library, false, false);
            if (ToolButton(BrowserImport,UiIcon.Download, ShortcutLabel("导入场景", "匯入場景", "Import scene", "シーンの読込")))
                OpenFolderField();
            if (ToolButton(BrowserTime,UiIcon.Clock, ShortcutLabel("显示观看时长", "顯示觀看時長", "Show viewing time", "視聴時間"), showTime))
                showTime = !showTime;
            if (Chip(BrowserUpdates,ShortCheck,UiIcon.Network)) OpenResources();
            if (notifications.Count > 0) UpdateDot(BrowserUpdates.xMax,BrowserUpdates.y+2);
            if (BrowserBox.width<888 ? ToolButton(BrowserOffline,UiIcon.Folder,OfflineTitle)
                : Chip(BrowserOffline,OfflineTitle,UiIcon.Folder)) OpenResources(local:true);
            float statusLeft = BrowserOffline.xMax+17;
            float statusWidth = BrowserClear.x - statusLeft - 12;
            if (ListNoticeVisible)
            {
                Type(new Rect(statusLeft,footer-22,statusWidth,22), noticeTitle, 14, Ocean, true);
                Type(new Rect(statusLeft,footer,statusWidth,22), noticeDetail, 13, Subtle);
            }
            else if (e.type == EventType.Repaint)
                Type(new Rect(statusLeft,footer-18,statusWidth,36), string.Format(
                    ShortcutLabel("{0} 个场景", "{0} 個場景", "{0} scenes", "全 {0} 件"), count), 14, Subtle);
            bool clear = Chip(BrowserClear,ClearTitle,UiIcon.Clear);
            string shuffle = ShortcutLabel("随机播放","隨機播放","Shuffle","ランダム");
            bool random = count > 0 && Chip(BrowserRandom,shuffle,UiIcon.Random,primary:true);
            if (count == 0) InactiveSceneButton(BrowserRandom,UiIcon.Random,shuffle,
                ShortcutLabel("没有场景","沒有場景","No scenes","対象なし"));
            var chosen = SceneTiles(item);
            if (clear) ClearBrowser();
            else if (random && count != 0 && results != null)
            {
                int skip = Array.FindIndex(results, scene => scene.Key == item.Key);
                int pick = picker.Next(skip < 0 || count == 1 ? count : count - 1);
                chosen = results[skip >= 0 && count > 1 && pick >= skip ? pick + 1 : pick];
                place.focus = chosen.Key;
                place.anchor = null;
            }
            if (dropdown != 0) OpenChoices();
            FinishSurface();
            if (!close && chosen == null) return;
            GUI.FocusControl(null);
            ShowList(item);
            if (chosen != null && (chosen != item || stage.NeedsCheck(library))) select(chosen);
        }
    }
}
