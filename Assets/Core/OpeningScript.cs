// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace LumaDeck
{
    public enum OpeningCommandKind { Other, Show, Wait, Clear }

    public sealed partial class OpeningCommand
    {
        public OpeningCommandKind Kind { get; }
        public int ScriptRow { get; }
        public long GroupId { get; }
        public int SelectionGroup { get; }
        public long Background { get; }
        public string VoiceId { get; }
        public string Sound { get; }
        public int WaitMs { get; }
        public int X { get; }
        public int Y { get; }
        public string Mode { get; }
        public int Parameter { get; }
        public string Text { get; } = "";
        // Offset points to the marker in Text, before stripping any markup.
        public IReadOnlyList<(int offset, int ms)> InlineWaits { get; } = Array.Empty<(int, int)>();

        static readonly Regex Pause = new(@"\[wa:\s*([0-9]+)\]");

        internal OpeningCommand(JObject command)
        {
            ScriptRow = DialogData.Number(command, "row");
            GroupId = (long?)command["group"] ?? 0;
            SelectionGroup = (int?)command["choice"] ?? 0;
            Background = (long?)command["background"] ?? 0;
            VoiceId = (string)command["voice"] ?? "";
            Sound = (string)command["sound"];
            Kind = (string)command["op"] switch
            {
                "show" => OpeningCommandKind.Show,
                "wait" => OpeningCommandKind.Wait,
                "clear" => OpeningCommandKind.Clear,
                "other" => OpeningCommandKind.Other,
                _ => throw new InvalidDataException("Unknown subtitle operation")
            };
            if (Kind == OpeningCommandKind.Wait)
                WaitMs = DialogData.Number(command, "ms");
            if (Kind != OpeningCommandKind.Show) return;
            X = DialogData.Number(command, "x", signed: true);
            Y = DialogData.Number(command, "y", signed: true);
            Parameter = DialogData.Number(command, "stepMs");
            Mode = DialogData.Text(command, "mode");
            Text = (string)command["text"] ?? "";
            InlineWaits = Pause.Matches(Text).Cast<Match>()
                .Select(m => (m.Index, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))).ToArray();
        }
    }

    public sealed partial class Library
    {
        public IReadOnlyList<OpeningCommand> OpeningScript(SceneInfo item, CaptionLanguage language)
            => DialogData.Script(ReadSceneFile(item, SubtitleFile(language)));
    }
}
