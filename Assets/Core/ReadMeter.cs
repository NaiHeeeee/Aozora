// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe


using System;

namespace LumaDeck
{
    // The worker only publishes the latest counter. Sample on the UI thread using an unscaled clock.
    public sealed class ReadMeter
    {
        volatile LibraryCheck.Progress latest;
        LibraryCheck.Progress previous;
        double sampled, lastChange, rate;
        long count;

        public void Report(LibraryCheck.Progress value) => latest = value;
        public LibraryCheck.Progress Current => latest;
        public double PerSecond => rate;
        public long? RemainingSeconds { get; private set; }
        public bool Sampled { get; private set; }

        public LibraryCheck.Progress Sample(double now)
        {
            var status = latest;
            if (status == null) return null;
            bool bySize = status.TotalBytes > 0 || status.Phase == ReadPhase.Feed;
            long done = bySize ? status.Bytes : status.Done;
            long total = bySize ? status.TotalBytes : status.Total;
            if (previous == null || status.Phase != previous.Phase || total != (bySize ? previous.TotalBytes : previous.Total)
                || done < count || now < sampled)
            {
                count = done;
                sampled = lastChange = now;
                rate = 0;
                Sampled = false;
                RemainingSeconds = null;
            }
            previous = status;
            double elapsed = now - sampled;
            if (elapsed >= .25 || !Sampled && elapsed >= .025 && done > count)
            {
                if (done > count)
                {
                    double sample = (done - count) / elapsed;
                    rate = rate == 0 ? sample : rate + (sample - rate) * (1 - Math.Exp(-elapsed / 1.5));
                    lastChange = now;
                }
                else rate = now - lastChange >= 2 ? 0 : rate * Math.Exp(-elapsed / 1.5);
                count = done;
                sampled = now;
                Sampled = true;
            }
            RemainingSeconds = rate > 0 && total > done ? (long)Math.Ceiling((total - done) / rate) : null;
            return status;
        }
    }
}
