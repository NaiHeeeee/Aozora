// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Globalization;
using System.Linq;
using static LumaDeck.NativeFiles;

namespace LumaDeck.Tools
{
    internal static class Program
    {
        const string Usage =
            "init NEW_FOLDER | verify LIBRARY | reindex LIBRARY REVISION | rollback LIBRARY REVISION | draft LIBRARY FOLDER | publish LIBRARY FOLDER REVISION | " +
            "import LIBRARY REVISION SCENE_JSON | voice LIBRARY REVISION ASSET OGG | find LIBRARY KEY | unused LIBRARY";

        static int Main(string[] args)
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            try
            {
                if (args.Length == 2 && args[0] == "init")
                    Summary(Store.Initialize(args[1]));
                else if (args.Length == 2 && args[0] == "verify")
                {
                    var library = Library.Open(args[1], allowEmpty: true);
                    library.VerifyAll(default);
                    Summary(library);
                }
                else if (args.Length == 3 && args[0] == "reindex")
                    Summary(Store.Reindex(Local(args[1]), args[2]));
                else if (args.Length == 3 && args[0] == "rollback")
                {
                    Store.Activate(Local(args[1]), args[2]);
                    Summary(Library.Open(args[1]));
                }
                else if (args.Length >= 2)
                {
                    switch (args[0], args.Length)
                    {
                        case ("draft", 3): new Maintenance(args[1]).Draft(args[2]); return 0;
                        case ("find", 3): new Maintenance(args[1]).Find(args[2]); return 0;
                        case ("unused", 2): new Maintenance(args[1]).Unused(); return 0;
                        case ("publish", 4): new Maintenance(args[1]).Publish(args[2], args[3]); break;
                        case ("import", 4): new Maintenance(args[1]).Import(args[2], args[3]); break;
                        case ("voice", 5): new Maintenance(args[1]).ReplaceVoice(args[2], args[3], args[4]); break;
                        default: throw new ArgumentException(Usage);
                    }
                    Summary(Library.Open(args[1]));
                }
                else throw new ArgumentException(Usage);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error.GetBaseException().Message);
                if (error.InnerException != null) Console.Error.WriteLine(error.Message);
                return 1;
            }
        }

        static void Summary(Library library)
        {
            var objects = library.Current.Objects.Values.GroupBy(obj => obj.Relative).ToArray();
            Console.WriteLine($"Verified {library.RevisionId} index={library.Current.IndexHash} scenes={library.Scenes.Count} " +
                $"assets={library.Current.Objects.Count} objects={objects.Length} bytes={objects.Sum(g => g.First().Bytes)}");
        }
    }
}
