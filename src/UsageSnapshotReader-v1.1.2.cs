
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace DeepSeekBadge
{
    public class Snapshot
    {
        public long? LatestTotal { get; set; }
        public long? LatestInput { get; set; }
        public long? LatestOutput { get; set; }
        public long TodayTotal { get; set; }
        public int SessionCount { get; set; }
        public DateTimeOffset? LatestAt { get; set; } public int ActiveCalls { get; set; }
    }

    public class UsageSnapshotReader
    {
        private class FileMeta
        {
            public long Length;
            public DateTime LastWriteUtc;
            public long? LastUsageTotal, LastUsageInput, LastUsageOutput;
            public DateTimeOffset? LastUsageAt;
            public long? LastCompletedTotal, LastCompletedInput, LastCompletedOutput;
            public DateTimeOffset? LastCompletedAt;
            public bool HasCompleted;
            public long TodayTotal;
            public int SessionCount; public DateTime ParsedDay; public string SessionId; public DateTimeOffset? ActiveSince;
        }

        private readonly string _dir;
        private readonly Dictionary<string, FileMeta> _cache = new Dictionary<string, FileMeta>(StringComparer.OrdinalIgnoreCase);
        private readonly JavaScriptSerializer _ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public UsageSnapshotReader(string logDirectory) { _dir = logDirectory; }

        public Snapshot Read()
        {
            var snap = new Snapshot();
            if (string.IsNullOrEmpty(_dir) || !Directory.Exists(_dir)) return snap;

            var files = Directory.GetFiles(_dir, "*.jsonl", SearchOption.TopDirectoryOnly);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var sessionIds=new HashSet<string>(StringComparer.Ordinal);
            var today = DateTimeOffset.Now.Date;

            foreach (var f in files)
            {
                seen.Add(f);
                FileInfo fi;
                try { fi = new FileInfo(f); } catch { continue; }
                if (!fi.Exists) continue;

                FileMeta meta;
                if (!_cache.TryGetValue(f, out meta) || meta.Length != fi.Length || meta.LastWriteUtc != fi.LastWriteTimeUtc || meta.ParsedDay != today)
                {
                    meta = ParseFile(f, fi, today);
                    _cache[f] = meta;
                }
                else
                {
                    // Recompute today's total if day rolled over
                    if (meta.LastUsageAt.HasValue && meta.LastUsageAt.Value.ToLocalTime().Date != today)
                        meta.TodayTotal = 0;
                }

                sessionIds.Add(meta.SessionId ?? f); if(meta.ActiveSince.HasValue){var age=(DateTimeOffset.Now-meta.ActiveSince.Value).TotalSeconds;if(age>=0&&age<=180)snap.ActiveCalls++;}
                snap.TodayTotal += meta.TodayTotal;

                if (meta.HasCompleted && meta.LastCompletedAt.HasValue)
                {
                    if (!snap.LatestAt.HasValue || meta.LastCompletedAt.Value > snap.LatestAt.Value)
                    {
                        snap.LatestAt = meta.LastCompletedAt;
                        snap.LatestTotal = meta.LastCompletedTotal;
                        snap.LatestInput = meta.LastCompletedInput;
                        snap.LatestOutput = meta.LastCompletedOutput;
                    }
                }
                if (meta.LastUsageAt.HasValue && (!meta.LastCompletedAt.HasValue || meta.LastUsageAt.Value > meta.LastCompletedAt.Value))
                {
                    if (!snap.LatestAt.HasValue || meta.LastUsageAt.Value > snap.LatestAt.Value)
                    {
                        snap.LatestAt = meta.LastUsageAt;
                        snap.LatestTotal = meta.LastUsageTotal;
                        snap.LatestInput = meta.LastUsageInput;
                        snap.LatestOutput = meta.LastUsageOutput;
                    }
                }
            }

            foreach (var k in _cache.Keys.Where(k => !seen.Contains(k)).ToList())
                _cache.Remove(k);
            snap.SessionCount=sessionIds.Count;return snap;
        }

        private FileMeta ParseFile(string path, FileInfo fi, DateTime today)
        {
            var m = new FileMeta { Length = fi.Length, LastWriteUtc = fi.LastWriteTimeUtc, ParsedDay = today };
            long? pendingTotal = null, pendingInput = null, pendingOutput = null;
            DateTimeOffset? pendingAt = null; DateTimeOffset? lastTs=null;

            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var sr = new StreamReader(fs, Encoding.UTF8))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue; if(line.IndexOf("\"assistant_message\"",StringComparison.Ordinal)>=0)continue;
                        Dictionary<string, object> obj;
                        try { obj = _ser.Deserialize<Dictionary<string, object>>(line); }
                        catch { continue; }
                        if (obj == null) continue;

                        object typeObj;
                        if (!obj.TryGetValue("type", out typeObj)) continue;
                        var type = typeObj as string;
                        if (type == null) continue; var observed=ExtractTime(obj);if(observed.HasValue)lastTs=observed;

                        if (type == "thread.started")
                        {
                            m.SessionCount++; m.ActiveSince=lastTs; object tid; if(obj.TryGetValue("thread_id",out tid)&&tid!=null)m.SessionId=tid.ToString();
                        }
                        else if (type == "user_message") { pendingTotal=pendingInput=pendingOutput=null;pendingAt=null;m.ActiveSince=lastTs; } else if (type == "usage")
                        {
                            m.ActiveSince=null;long? tot, inp, outp;
                            ExtractUsage(obj, out tot, out inp, out outp);
                            if (tot.HasValue || inp.HasValue || outp.HasValue)
                            {
                                pendingTotal = tot; pendingInput = inp; pendingOutput = outp;
                                pendingAt = ExtractTime(obj)??lastTs;
                                m.LastUsageTotal = tot; m.LastUsageInput = inp; m.LastUsageOutput = outp;
                                m.LastUsageAt = pendingAt;
                                if (tot.HasValue && pendingAt.HasValue && pendingAt.Value.ToLocalTime().Date == today)
                                    m.TodayTotal += tot.Value;
                            }
                        }
                        else if(type=="status"){object status; if(obj.TryGetValue("status",out status)||obj.TryGetValue("state",out status)){string q=Convert.ToString(status).ToLowerInvariant();if(q.Contains("fail")||q.Contains("timeout")||q.Contains("error")||q.Contains("cancel")||q.Contains("completed"))m.ActiveSince=null;} } else if (type == "turn.completed")
                        {
                            m.ActiveSince=null;var at = ExtractTime(obj)??lastTs;
                            if (pendingTotal.HasValue || pendingInput.HasValue || pendingOutput.HasValue)
                            {
                                m.HasCompleted = true;
                                m.LastCompletedTotal = pendingTotal;
                                m.LastCompletedInput = pendingInput;
                                m.LastCompletedOutput = pendingOutput;
                                m.LastCompletedAt = at ?? pendingAt;
                            }
                            else
                            {
                                // Latest end lacks usage -> null, not 0
                                m.HasCompleted = true;
                                m.LastCompletedTotal = null;
                                m.LastCompletedInput = null;
                                m.LastCompletedOutput = null;
                                m.LastCompletedAt = at ?? pendingAt;
                            }
                            pendingTotal = pendingInput = pendingOutput = null;
                            pendingAt = null;
                        }
                    }
                }
            }
            catch { }

            return m;
        }

        private static void ExtractUsage(Dictionary<string, object> obj, out long? total, out long? input, out long? output)
        {
            total = input = output = null;
            Dictionary<string, object> u = obj;
            object nested;
            if (obj.TryGetValue("usage", out nested) && nested is Dictionary<string, object>)
                u = (Dictionary<string, object>)nested;

            total = GetLong(u, "total_tokens");
            input = GetLong(u, "prompt_tokens") ?? GetLong(u, "input_tokens");
            output = GetLong(u, "completion_tokens") ?? GetLong(u, "output_tokens"); if(!total.HasValue && input.HasValue && output.HasValue)total=input.Value+output.Value;
        }

        private static long? GetLong(Dictionary<string, object> d, string key)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return null;
            if (v is long) return (long)v;
            if (v is int) return (int)v;
            if (v is double) return (long)(double)v;
            if (v is decimal) return (long)(decimal)v;
            long parsed;
            if (v is string && long.TryParse((string)v, out parsed)) return parsed;
            return null;
        }

        private static DateTimeOffset? ExtractTime(Dictionary<string, object> obj)
        {
            foreach (var key in new[] { "timestamp", "ts", "at", "time", "created_at" })
            {
                object v;
                if (!obj.TryGetValue(key, out v) || v == null) continue;
                if (v is DateTimeOffset) return (DateTimeOffset)v;
                if (v is DateTime) return new DateTimeOffset((DateTime)v);
                var s = v as string;
                if (s != null)
                {
                    DateTimeOffset dto;
                    if (DateTimeOffset.TryParse(s, out dto)) return dto;
                }
            }
            return null;
        }
    }
}
