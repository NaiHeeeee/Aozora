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
        internal sealed class MusicPanel
        {
            const float Row = 50, TabDuration = .1f, PanelDuration = .25f;
            const string Search = "playlist-search";
            readonly Deck deck;
            readonly GUIStyle field;
            readonly ListMotion motion = new();
            (MusicTrack track, string title, string author, string search)[] all, rows;
            Stage owner;
            MusicTrack saved;
            int revision, cursor;
            string query;
            float opened, scroll, closing = -1;
            bool locateTrack;
            bool readFailed, previewPending, focusSearch;

            internal MusicPanel(Deck deck)
            {
                this.deck = deck;
                field = new GUIStyle(deck.text) { alignment = TextAnchor.MiddleLeft, fontSize = 14,
                    padding = new RectOffset(39, 2, 0, 0) };
                field.normal.textColor = field.focused.textColor = InkBlue.gamma;
            }

            string L(string zh, string tw, string en, string ja) => deck.ShortcutLabel(zh, tw, en, ja);
            internal bool Visible => owner != null;
            internal bool Closing => closing >= 0;
            internal bool Expanded { get; private set; }
            internal int Count => rows?.Length ?? 0;
            internal bool Searching => Expanded && GUI.GetNameOfFocusedControl() == Search;
            internal float Scroll => scroll;
            internal (float tab, float panel) Offsets => !Visible ? default :
                SlideOffsets((Closing ? closing : Time.unscaledTime) - opened, Closing ? Time.unscaledTime - closing : -1);

            // Reverse even a partial opening without a jump.
            internal static (float tab, float panel) SlideOffsets(float age, float exit = -1)
            {
                float tab = 100 / 3f * Slide(TabDuration - age, TabDuration, 0);
                if (exit >= 0)
                {
                    tab *= Slide(exit, TabDuration, 1);
                    age = Mathf.Min(age, PanelDuration) - exit;
                }
                return (tab, 1000 / 3f * Slide(age, PanelDuration, 1));
            }

            internal void Open(Library library, Stage stage)
            {
                if (Visible && owner == stage && !Closing && Expanded && !readFailed && revision == library?.Revision) return;
                Close();
                if (library == null || stage?.Audio == null) return;
                owner = stage;
                opened = Time.unscaledTime;
                Expanded = true;
                query = "";
                ReadRows(library);
            }

            void ReadRows(Library library)
            {
                revision = library.Revision;
                readFailed = false;
                try
                {
                    saved = owner.Audio.SavedTrack;
                    all = library.Playlist().Select(track =>
                    {
                        var (name, artist) = library.MusicInfo(track);
                        return (track, name, artist, name + "\n" + artist + "\n" + track.Id);
                    }).ToArray();
                }
                catch (Exception error) when (LocalAudio.MusicDataError(error))
                {
                    readFailed = true;
                    saved = null;
                    all = Array.Empty<(MusicTrack, string, string, string)>();
                }
                Filter(query);
                locateTrack = query.Length == 0;
            }

            internal void CancelDrag() => motion.Stop();

            internal void Close()
            {
                if (owner != null && owner.Audio) owner.Audio.CancelAudition();
                CancelDrag();
                closing = -1;
                owner = null;
                saved = null;
                all = rows = null;
                Expanded = previewPending = focusSearch = false;
            }

            void Dismiss()
            {
                GUI.FocusControl(null);
                GUIUtility.hotControl = 0;
                CancelDrag();
                owner.Audio.CancelAudition();
                previewPending = focusSearch = false;
                closing = Time.unscaledTime;
            }

            void Filter(string value)
            {
                CancelDrag();
                query = value;
                string key = query.Trim();
                rows = key.Length == 0 ? all : all.Where(r => r.search.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
                scroll = 0;
                cursor = -1;
                locateTrack = false;
            }

            void ToggleList()
            {
                GUI.FocusControl(null);
                GUIUtility.hotControl = 0;
                focusSearch = false;
                Expanded = !Expanded;
                Filter("");
                locateTrack = Expanded;
            }

            static bool SameFile(MusicTrack a, MusicTrack b) =>
                string.Equals(a?.File, b?.File, StringComparison.OrdinalIgnoreCase);

            static string Clock(float seconds)
            {
                int total = Mathf.FloorToInt(seconds);
                return $"{total / 60:00}:{total % 60:00}";
            }

            void Preview(LocalAudio audio, MusicTrack choice)
            {
                audio.MusicError = false;
                audio.Preview(choice);
                previewPending = AudioListener.pause && audio.ChoosingSong;
            }

            internal void Draw(Library library, Stage stage)
            {
                if (!Visible) return;
                if (stage != owner || !owner.Audio || library == null) { Close(); return; }
                var e = Event.current;
                if (Closing)
                {
                    if (e.type != EventType.Repaint) return;
                    if (Time.unscaledTime - closing >= Mathf.Clamp(closing - opened, TabDuration, PanelDuration))
                    {
                        Close();
                        return;
                    }
                }
                else if (revision != library.Revision) ReadRows(library);
                if (e.type == EventType.KeyDown && string.IsNullOrEmpty(Input.compositionString))
                {
                    if (e.keyCode == KeyCode.Escape)
                    {
                        if (Expanded) ToggleList();
                        else Dismiss();
                        e.Use();
                        return;
                    }
                    if (e.control && e.keyCode == KeyCode.F)
                    {
                        Expanded = focusSearch = true;
                        e.Use();
                    }
                }

                float width = UiWidth < 1024 ? 402 : UiWidth < 1360 ? 432 : 456;
                float height = Mathf.Min(804, UiHeight - (UiHeight < 620 ? 28 : 44));
                float x = UiWidth - width - 24 + Offsets.panel * (width + 24) * .003f;
                var panel = new Rect(x, (UiHeight - height) / 2, width, Expanded ? height : 358);
                var search = new Rect(x + 18, panel.y + 288, width - 36, 38);
                if (e.type == EventType.MouseDown)
                {
                    if (!Expanded || !Over(search)) GUI.FocusControl(null);
                    if (!Over(panel) && e.button == 0)
                    {
                        Dismiss();
                        e.Use();
                        return;
                    }
                }

                var audio = owner.Audio;
                if (!audio.ChoosingSong) previewPending = false;
                Paint(BoundsUI, new Color32(7, 18, 37, 28));
                Surface(panel, PaperWhite, 12, 55);
                deck.Ribbon(new Rect(x, panel.y - 10, width, 55), deck.MusicTitle, 126);
                deck.PanelText(new Rect(x + 166, panel.y + 6, width - 224, 44),
                    owner.Info.NameFor(deck.Strings.Locale), 15, Subtle, true);
                if (deck.ToolButton(Center(panel.xMax - 34, panel.y + 29, 36), UiIcon.Close, deck.DismissTitle))
                {
                    Dismiss();
                    return;
                }
                DrawPlayer(library, audio, new Rect(x + 18, panel.y + 58, width - 36, 148));
                DrawStatus(library, audio, new Rect(x + 18, panel.y + 212, width - 36, 34));
                var header = new Rect(x + 18, panel.y + 250, width - 36, 32);
                Paint(header, Over(header) ? Ice : Frost, 8);
                UiArt.Draw(Center(header.x + 18, header.center.y, 24), UiIcon.MusicNote);
                deck.Headline(new Rect(header.x + 36, header.y, header.width - 138, header.height),
                    L("播放列表", "播放清單", "Playlist", "プレイリスト"), 16, Ocean);
                var count = Center(header.xMax - 61, header.center.y, 48, 22);
                Cut(count, Ocean);
                deck.Type(count, Count.ToString(), 13, Color.white, true, TextAnchor.MiddleCenter);
                if (e.type == EventType.Repaint)
                {
                    var pivot = new Vector2(header.xMax - 16, header.center.y);
                    var matrix = GUI.matrix;
                    GUI.matrix = matrix * Matrix4x4.TRS(pivot, Quaternion.Euler(0, 0, Expanded ? 90 : -90), Vector3.one);
                    try { UiArt.Draw(Center(0, 0, 22), UiIcon.Back); }
                    finally { GUI.matrix = matrix; }
                }
                if (deck.Press(header)) { ToggleList(); return; }
                if (Expanded)
                {
                    var list = new Rect(search.x, search.yMax + 8, search.width - 12, panel.yMax - 70 - search.yMax - 8);
                    DrawSearch(audio, search, list.height);
                    DrawList(audio, list);
                }
                DrawActions(audio, new Rect(x + 18, panel.yMax - 54, width - 36, 38));
                deck.FinishSurface();
            }

            void DrawPlayer(Library library, LocalAudio audio, Rect box)
            {
                var music = audio.Music;
                var audition = audio.AuditionSource;
                var choice = audio.AuditionTrack ?? audio.Track;
                bool loaded = audition && audition.clip;
                bool playing = loaded ? audition.isPlaying :
                    !AudioListener.pause && music != null && music.Current.clip && !music.Paused && !music.Finished;
                bool ended = loaded ? !playing && !audio.AuditionPaused : music?.Finished == true;
                bool preview = loaded || (audio.Previewing && !audio.SelectionSaved);
                var (title, artist) = choice != null ? library.MusicInfo(choice) : (L("暂无音乐", "無音樂", "No music", "楽曲なし"), "");
                string state = audio.ChoosingSong ? L("加载中", "載入中", "Loading", "読込中") :
                    ended ? L("播放结束", "播放結束", "Ended", "再生終了") :
                    !playing ? L("已暂停", "已暫停", "Paused", "一時停止") :
                    preview ? L("试听中", "試聽中", "Preview", "試聴中") :
                    audio.CustomMusic ? L("自选曲", "自選曲", "Custom", "選択曲") : L("场景原曲", "場景原曲", "Original", "原曲");

                Paint(box, Night, 12);
                Weave(Grow(box, -6), new Color32(127, 214, 255, 18));
                UiArt.DrawDock(Center(box.x + 33, box.y + 32, 46),1);
                deck.PanelText(new Rect(box.x + 65, box.y + 3, box.width - 77, 34), title, 19, Color.white, true);
                deck.Type(new Rect(box.x + 65, box.y + 37, box.width - 170, 21), artist, 13, Ice);
                var badge = new Rect(box.xMax - 94, box.y + 36, 82, 22);
                Cut(badge, preview && playing ? Lemon : playing ? Pool : Pearl);
                deck.Type(badge, state, 12, Ocean, true, TextAnchor.MiddleCenter);

                float length = loaded ? audition.clip.length : music?.Duration ?? 0;
                float now = ended ? length : loaded ? audition.time : music?.Position ?? 0;
                float ratio = length > 0 ? Mathf.Clamp01(now / length) : 0;
                var bar = new Rect(box.x + 67, box.y + 71, box.width - 134, 4);
                Paint(bar, Slate, 2);
                bar.width *= ratio;
                Paint(bar, Sky, 2);
                Paint(Center(bar.xMax, bar.center.y, 9), Color.white, 5);
                deck.Type(new Rect(box.x + 12, box.y + 61, 50, 24), Clock(now), 12, Ice, align: TextAnchor.MiddleCenter);
                deck.Type(new Rect(box.xMax - 62, box.y + 61, 50, 24), Clock(length), 12, Ice, align: TextAnchor.MiddleCenter);

                Rect Slot(int i) => Center(box.center.x + i * 64, box.y + 118, i == 0 ? 44 : 38);
                if (deck.ToolButton(Slot(-2), UiIcon.Random, L("随机播放", "隨機播放", "Shuffle", "シャッフル"), audio.Shuffle, true))
                    audio.Shuffle = !audio.Shuffle;
                bool back = deck.ToolButton(Slot(-1), UiIcon.Previous, L("上一曲", "上一首", "Previous", "前の曲"), dark: true);
                string play = playing ? L("暂停", "暫停", "Pause", "一時停止") :
                    AudioListener.pause && !loaded ? L("试听", "試聽", "Preview", "試聴") : L("播放", "播放", "Play", "再生");
                var face = Slot(0);
                int playId = GUIUtility.GetControlID(FocusType.Keyboard,face);
                bool hot = deck.Hovered(face,playId);
                bool down = hot && GUIUtility.hotControl == playId;
                Paint(Center(face.center.x, face.center.y + 2, 44), SunHeld, 22);
                face.y += down ? 2 : hot ? -1 : 0;
                Paint(face, PrimaryFill(hot, down), 22);
                UiArt.Draw(Grow(face, -6), playing ? UiIcon.Pause : UiIcon.Play,tint:SunInk);
                bool toggle = deck.Press(playId,Slot(0),play,false);
                bool next = deck.ToolButton(Slot(1), UiIcon.Next, L("下一曲", "下一首", "Next", "次の曲"), dark: true);
                if (deck.ToolButton(Slot(2), UiIcon.Replay, L("单曲循环", "單曲循環", "Repeat track", "1曲リピート"), audio.Repeat, true))
                    audio.Repeat = !audio.Repeat;
                if (loaded && audition.loop != audio.Repeat) audition.loop = audio.Repeat;
                if (back || next || (toggle && !audio.ChoosingSong))
                {
                    audio.MusicError = false;
                    if (toggle) audio.TogglePlay();
                    else audio.MoveMusic(back ? -1 : 1);
                    previewPending = AudioListener.pause && audio.ChoosingSong;
                }
            }

            void DrawStatus(Library library, LocalAudio audio, Rect box)
            {
                bool audition = audio.AuditionSource || previewPending;
                var source = audio.AuditionSource ? audio.AuditionSource : audio.Music?.Current;
                bool muted = source && (source.mute || source.volume == 0);
                string message;
                if (readFailed) message = L("曲库无法加载", "無法載入曲庫", "Couldn’t load playlist", "曲リストの読込に失敗しました");
                else if (audio.MusicError) message = L("加载失败，请重新选曲", "載入失敗，請重新選曲", "Couldn’t load track. Select another.", "読み込めません。曲を選び直してください");
                else if (audition)
                {
                    message = muted ? L("试听已静音，原曲保持暂停", "試聽已靜音，原曲維持暫停", "Preview muted · original paused", "消音で試聴中 · 元の曲は一時停止中") :
                        audio.Track == null ? L("场景已暂停", "場景已暫停", "Scene paused", "シーン停止中") :
                        L("原曲已暂停", "原曲已暫停", "Original paused", "元の曲は一時停止中") + "  ·  " + library.MusicInfo(audio.Track).title;
                }
                else if (audio.ChoosingSong) message = L("正在载入音乐…", "正在載入音樂…", "Loading track…", "楽曲を読み込んでいます…");
                else if (AudioListener.pause && audio.SelectionSaved)
                    message = L("恢复播放时使用已保存的音乐", "恢復播放時使用已儲存的音樂", "Saved track will play on resume", "再開時に保存した曲を再生します");
                else if (muted)
                    message = L("音乐已静音，试听也将静音", "音樂已靜音，試聽也會靜音", "Music and previews are muted", "楽曲と試聴は消音中です");
                else if (AudioListener.pause)
                    message = L("场景保持暂停，选曲即可试听", "場景維持暫停，選曲即可試聽", "Preview a track while the scene stays paused", "シーンを止めたまま曲を試聴できます");
                else if (audio.SelectionSaved)
                    message = audio.Previewing ?
                        L("已保存，歌单继续播放","已儲存，歌單繼續播放","Saved · playlist continues","保存済み・リスト再生中") :
                        L("已保存为场景音乐", "已儲存為場景音樂", "Saved for this scene", "このシーンに保存しました");
                else message = L("选择曲目试听，保存后用于当前场景", "選曲試聽，儲存後用於此場景", "Select a track to preview it in this scene", "曲を選んで試聴し、このシーンに保存できます");

                bool error = readFailed || audio.MusicError;
                var link = new Rect(box.xMax - 110, box.y + 1, 110, 32);
                UiArt.Draw(Center(box.x + 11, box.center.y, 21),
                    error ? UiIcon.Warning : muted ? UiIcon.Mute : UiIcon.Info);
                box.xMin += 27;
                if (audition || readFailed) box.xMax = link.x - 8;
                deck.PanelText(box, message, 13, error ? Rose : Subtle);
                if (audition && deck.Chip(link, L("取消试听", "取消試聽", "End preview", "試聴を終了"), selected: true))
                {
                    audio.CancelAudition();
                    previewPending = false;
                }
                else if (!audition && readFailed && deck.Chip(link, L("重试", "重試", "Retry", "再試行"), UiIcon.Refresh))
                {
                    audio.MusicError = false;
                    ReadRows(library);
                }
                else if (!audition && !readFailed) GUIUtility.GetControlID(FocusType.Passive, link);
            }

            void DrawSearch(LocalAudio audio, Rect box, float viewHeight)
            {
                var e = Event.current;
                if (Count > 0 && e.type == EventType.KeyDown && (Searching || GUIUtility.keyboardControl == 0) &&
                    string.IsNullOrEmpty(Input.compositionString))
                {
                    int step = Mathf.Max(1, Mathf.FloorToInt(viewHeight / Row));
                    int next = e.keyCode switch
                    {
                        KeyCode.DownArrow => cursor + 1,
                        KeyCode.UpArrow => cursor - 1,
                        KeyCode.PageDown => cursor + step,
                        KeyCode.PageUp => cursor - step,
                        KeyCode.Home when !Searching => 0,
                        KeyCode.End when !Searching => Count - 1,
                        _ => int.MinValue
                    };
                    if (next != int.MinValue)
                    {
                        CancelDrag();
                        cursor = Mathf.Clamp(next, 0, Count - 1);
                        scroll = Mathf.Clamp(scroll, (cursor + 1) * Row - viewHeight, cursor * Row);
                        e.Use();
                    }
                    else if ((Searching || cursor >= 0) && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
                    {
                        cursor = Mathf.Max(cursor, 0);
                        Preview(audio, rows[cursor].track);
                        e.Use();
                    }
                }
                Paint(Grow(box, 1), Searching ? Accent : Rule, 10);
                Paint(box, Color.white, 9);
                UiArt.Draw(Center(box.x + 20, box.center.y, 23), UiIcon.Search);
                GUI.SetNextControlName(Search);
                string input = GUI.TextField(new Rect(box.x, box.y, box.width - 40, box.height), query, 100, field);
                if (focusSearch)
                {
                    GUI.FocusControl(Search);
                    focusSearch = false;
                }
                if (input.Length == 0 && !Searching)
                    deck.Type(new Rect(box.x + 39, box.y, box.width - 80, box.height),
                        L("搜索曲名、作者或编号", "搜尋曲名、作者或編號", "Search by title, artist or ID", "曲名、作曲者、番号で検索"), 14, Subtle);
                if (deck.ToolButton(Center(box.xMax - 20, box.center.y, 32), UiIcon.Clear,
                    L("清空搜索", "清除搜尋", "Clear search", "検索をクリア"), size: 13))
                {
                    input = "";
                    GUI.FocusControl(Search);
                }
                if (input != query) Filter(input);
            }

            void DrawList(LocalAudio audio, Rect view)
            {
                if (locateTrack)
                {
                    locateTrack = false;
                    var track = audio.AuditionTrack ?? audio.Track;
                    int active = Array.FindIndex(rows,r => SameFile(r.track,track));
                    int above = Mathf.Max(0, (Mathf.FloorToInt(view.height/Row)-1)/2);
                    if (active >= 0) scroll = Mathf.Max(0, active-above) * Row;
                }
                float height = Row * Count;
                var rail = new Rect(view.xMax + 5, view.y, 7, view.height);
                Rect thumb = motion.Move(view, rail, height, ref scroll, false, !Closing);
                DrawScrollbar(rail, thumb);
                bool inside = Over(view);
                var current = audio.AuditionTrack ?? audio.Track;
                GUI.BeginGroup(view);
                if (Count == 0)
                {
                    UiArt.Draw(Center(view.width / 2, view.height / 2 - 16, 44), readFailed ? UiIcon.Warning : UiIcon.Search);
                    deck.Type(Center(view.width / 2, view.height / 2 + 24, view.width - 12, 28), readFailed ?
                        L("请重试加载曲库", "請重試載入曲庫", "Retry loading the playlist", "曲リストを再読込してください") :
                        L("未找到匹配的音乐", "找不到符合的音樂", "No matching tracks", "該当する楽曲がありません"),
                        14, Subtle, align: TextAnchor.MiddleCenter);
                }
                int chosen = -1;
                for (int i = Mathf.Max(0, Mathf.FloorToInt(scroll / Row)); i < Count; i++)
                {
                    float top = i * Row - scroll;
                    if (top >= view.height) break;
                    var row = rows[i];
                    var item = new Rect(0, top + 1, view.width, Row - 2);
                    bool selected = SameFile(row.track, current);
                    bool hover = inside && Over(item);
                    if (cursor == i) Paint(item, CyanEdge, 8);
                    if (selected || hover || cursor == i)
                        Paint(cursor == i ? Grow(item, -2) : item, selected ? Ice : Frost, 7);
                    var icon = Center(23, top + 25, 26);
                    if (hover || selected) UiArt.Draw(icon, hover ? UiIcon.Play : UiIcon.MusicNote);
                    else deck.Type(icon, (i + 1).ToString(), 12, Subtle, align: TextAnchor.MiddleCenter);
                    deck.Type(new Rect(46, top + 4, view.width - 115, 22), row.title, 15, selected ? Accent : InkBlue, true);
                    deck.Type(new Rect(46, top + 24, view.width - 115, 20), row.author, 13, Subtle);
                    deck.Type(new Rect(view.width - 66, top, 55, Row), "#" + row.track.Id, 12, Subtle, align: TextAnchor.MiddleRight);
                    item.position += view.position;
                    if (motion.Clicked(item)) chosen = i;
                }
                GUI.EndGroup();
#if !LUMA_PORTABLE
                if (deck.PanelInput.HasValue) deck.SetPanelMatrix(GUI.matrix);
#endif
                if (chosen < 0) return;
                cursor = chosen;
                deck.ButtonPressed?.Invoke(false);
                Preview(audio, rows[chosen].track);
            }

            void DrawActions(LocalAudio audio, Rect box)
            {
                Paint(new Rect(box.x, box.y - 10, box.width, 1), Rule);
                var original = new Rect(box.x, box.y, 88, box.height);
                var restore = new Rect(box.x + 96, box.y, 108, box.height);
                var apply = new Rect(box.x + 212, box.y, box.width - 212, box.height);
                bool Action(Rect r, string label, bool enabled, bool primary = false)
                {
                    if (enabled) return primary ? deck.Chip(r, label, UiIcon.Save, primary: true) : deck.Chip(r, label);
                    Enamel(new Rect(r.x - 3, r.y, r.width + 6, r.height), Frost, 0);
                    if (primary)
                    {
                        UiArt.Draw(Center(r.x + 24, r.center.y, 30), UiIcon.Save, .55f);
                        deck.Headline(new Rect(r.x + 45, r.y, r.width - 54, r.height), label, 15, Subtle);
                    }
                    else deck.Headline(Grow(r, -4), label, 15, Subtle, TextAnchor.MiddleCenter);
                    GUIUtility.GetControlID(FocusType.Passive, r);
                    return false;
                }
                bool preview = audio.Previewing || audio.AuditionSource;
                bool originalActive = !preview && !audio.UseCustomMusic && !audio.MusicError &&
                    (audio.Track == null || audio.HasMainClip);
                bool alreadySaved = audio.SelectionSaved;
                bool savedActive = !preview && alreadySaved && !audio.MusicError;
                bool reset = Action(original, L("恢复原曲", "還原原曲", "Original", "原曲に戻す"), !audio.ChoosingSong && !originalActive);
                string recallLabel = alreadySaved && audio.Previewing && !audio.AuditionSource ?
                    L("按场景播放","依場景播放","Scene mode","シーン再生") :
                    L("上次保存", "上次儲存", "Use saved", "保存曲に戻す");
                bool recall = Action(restore,recallLabel,!audio.ChoosingSong && saved != null && !savedActive);
                if (reset || recall)
                {
                    audio.MusicError = previewPending = false;
                    audio.SelectMusic(recall ? saved : null);
                }
                string saveLabel = alreadySaved ? L("已保存","已儲存","Saved","保存済み") :
                    L("保存到当前场景", "儲存至此場景", "Save for scene", "シーンに保存");
                if (Action(apply, saveLabel, audio.CanAssign, true))
                {
                    audio.MusicError = false;
                    if (!audio.AssignCurrent()) return;
                    saved = audio.Track;
                    deck.ListNotice("Track", saved.Id.ToString());
                }
            }
        }
    }
}
