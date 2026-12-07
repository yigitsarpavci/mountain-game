using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace Mountain
{
    public enum RaceEventKind : byte { Started = 0, Progress = 1, Finished = 2, Abandoned = 3 }
    public enum RacerStatus : byte { Racing = 0, Finished = 1, Abandoned = 2 }

    /// <summary>Compact packet sent when a player starts, misses a gate, finishes or leaves a race.</summary>
    public struct RacePacket
    {
        public RaceEventKind Kind;
        public ulong Sender;
        public FixedString64Bytes Map;
        public int CourseIndex;
        public double StartTime;
        public int Missed;
        public float FinalTotal;
    }

    /// <summary>One row in a shared multiplayer race heat, sorted in finishing order.</summary>
    public struct RaceStandingRow
    {
        public ulong Id;
        public bool IsLocal;
        public RacerStatus Status;
        public int Rank;            // 1, 2, 3... once finished; 0 while racing or abandoned
        public float TimeSeconds;   // final total if finished, live time (+penalties) if racing
        public int Missed;
    }

    /// <summary>
    /// Tracks friends racing the same course within a 10-second start window, computes live times
    /// and orders finishers. Pure logic so it is tested directly in EditMode.
    /// </summary>
    public class RaceHeatBoard
    {
        public const double JoinWindow = 10.0;
        public const double StaleRunningSeconds = CourseRun.LongestRun + 30.0;
        public const double StaleFinishedSeconds = 60.0;

        struct Entry
        {
            public ulong Id;
            public string Map;
            public int CourseIndex;
            public double StartTime;
            public int Missed;
            public RacerStatus Status;
            public float FinishTotal;
            public double FinishedAt;
            public double UpdatedAt;
        }

        readonly List<Entry> entries = new(NetSession.MaxPlayers);
        readonly List<int> matchIndices = new(NetSession.MaxPlayers);

        public int Version { get; private set; }

        int FindIndex(ulong id)
        {
            for (int i = 0; i < entries.Count; i++)
                if (entries[i].Id == id) return i;
            return -1;
        }

        public void Start(ulong id, string map, int courseIndex, double startTime, double now)
        {
            var e = new Entry
            {
                Id = id,
                Map = map ?? "",
                CourseIndex = courseIndex,
                StartTime = startTime,
                Missed = 0,
                Status = RacerStatus.Racing,
                FinishTotal = 0f,
                FinishedAt = 0d,
                UpdatedAt = now
            };
            int idx = FindIndex(id);
            if (idx >= 0) entries[idx] = e;
            else entries.Add(e);
            Version++;
        }

        public void Progress(ulong id, string map, int courseIndex, int missed, double now)
        {
            int idx = FindIndex(id);
            if (idx < 0) return;
            var e = entries[idx];
            if (e.Status != RacerStatus.Racing || e.CourseIndex != courseIndex
                || !string.Equals(e.Map, map ?? "", StringComparison.Ordinal))
                return;
            e.Missed = Mathf.Max(0, missed);
            e.UpdatedAt = now;
            entries[idx] = e;
            Version++;
        }

        public void Finish(ulong id, string map, int courseIndex, double startTime, int missed, float finalTotal, double now)
        {
            string safeMap = map ?? "";
            int idx = FindIndex(id);
            double keptStart = startTime;
            if (idx >= 0 && entries[idx].CourseIndex == courseIndex
                && string.Equals(entries[idx].Map, safeMap, StringComparison.Ordinal))
                keptStart = entries[idx].StartTime;

            var e = new Entry
            {
                Id = id,
                Map = safeMap,
                CourseIndex = courseIndex,
                StartTime = keptStart,
                Missed = Mathf.Max(0, missed),
                Status = RacerStatus.Finished,
                FinishTotal = Mathf.Max(0f, finalTotal),
                FinishedAt = now,
                UpdatedAt = now
            };
            if (idx >= 0) entries[idx] = e;
            else entries.Add(e);
            Version++;
        }

        public void Abandon(ulong id, string map, int courseIndex, double now)
        {
            int idx = FindIndex(id);
            if (idx < 0) return;
            var e = entries[idx];
            if (e.Status != RacerStatus.Racing || e.CourseIndex != courseIndex
                || !string.Equals(e.Map, map ?? "", StringComparison.Ordinal))
                return;
            e.Status = RacerStatus.Abandoned;
            e.UpdatedAt = now;
            entries[idx] = e;
            Version++;
        }

        public void Remove(ulong id)
        {
            int idx = FindIndex(id);
            if (idx < 0) return;
            entries.RemoveAt(idx);
            Version++;
        }

        public void Clear()
        {
            if (entries.Count == 0) return;
            entries.Clear();
            Version++;
        }

        public bool TryGetRunning(ulong id, out int courseIndex, out int missed)
        {
            int idx = FindIndex(id);
            if (idx >= 0 && entries[idx].Status == RacerStatus.Racing)
            {
                courseIndex = entries[idx].CourseIndex;
                missed = entries[idx].Missed;
                return true;
            }
            courseIndex = -1;
            missed = 0;
            return false;
        }

        public void Prune(double now)
        {
            bool changed = false;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                var e = entries[i];
                double limit = e.Status == RacerStatus.Racing ? StaleRunningSeconds : StaleFinishedSeconds;
                if (now - e.UpdatedAt > limit)
                {
                    entries.RemoveAt(i);
                    changed = true;
                }
            }
            if (changed) Version++;
        }

        /// <summary>True when at least one remote friend in the local player's heat is still racing.</summary>
        public bool HasRunningFriends(ulong localId, double now)
        {
            int localIdx = FindIndex(localId);
            if (localIdx < 0) return false;
            var local = entries[localIdx];
            if (local.Status == RacerStatus.Abandoned) return false;
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e.Id == localId || e.Status != RacerStatus.Racing) continue;
                if (e.CourseIndex != local.CourseIndex || !string.Equals(e.Map, local.Map, StringComparison.Ordinal)) continue;
                if (Math.Abs(e.StartTime - local.StartTime) <= JoinWindow && now - e.UpdatedAt <= StaleRunningSeconds)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Fills <paramref name="into"/> with everyone in the local player's 10-second race heat
        /// (finished racers in finishing order, then live racers, then abandoned). Returns 0 if
        /// no remote friend started the same course within <see cref="JoinWindow"/> seconds.
        /// </summary>
        public int FillStandings(ulong localId, double now, float localLiveOverride, List<RaceStandingRow> into)
        {
            into.Clear();
            int localIdx = FindIndex(localId);
            if (localIdx < 0) return 0;
            var local = entries[localIdx];
            if (local.Status == RacerStatus.Abandoned) return 0;

            matchIndices.Clear();
            bool hasFriend = false;
            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e.CourseIndex != local.CourseIndex || !string.Equals(e.Map, local.Map, StringComparison.Ordinal))
                    continue;
                if (Math.Abs(e.StartTime - local.StartTime) > JoinWindow) continue;
                matchIndices.Add(i);
                if (e.Id != localId) hasFriend = true;
            }
            if (!hasFriend) return 0;

            for (int i = 0; i < matchIndices.Count; i++)
            {
                var e = entries[matchIndices[i]];
                bool isLocal = e.Id == localId;
                float seconds;
                if (e.Status == RacerStatus.Finished)
                    seconds = e.FinishTotal;
                else if (e.Status == RacerStatus.Racing)
                    seconds = isLocal && localLiveOverride >= 0f
                        ? localLiveOverride
                        : Mathf.Max(0f, (float)(now - e.StartTime)) + e.Missed * CourseRun.MissPenalty;
                else
                    seconds = 0f;

                into.Add(new RaceStandingRow
                {
                    Id = e.Id,
                    IsLocal = isLocal,
                    Status = e.Status,
                    Rank = 0,
                    TimeSeconds = seconds,
                    Missed = e.Missed
                });
            }

            // Insertion sort (<= 16 players): zero allocations, deterministic tie-breaking.
            for (int i = 1; i < into.Count; i++)
            {
                var key = into[i];
                double keyFinAt = FinishedAtOf(key.Id);
                int j = i - 1;
                while (j >= 0 && Compare(into[j], FinishedAtOf(into[j].Id), key, keyFinAt) > 0)
                {
                    into[j + 1] = into[j];
                    j--;
                }
                into[j + 1] = key;
            }

            int rank = 1;
            for (int i = 0; i < into.Count; i++)
            {
                if (into[i].Status != RacerStatus.Finished) continue;
                var row = into[i];
                row.Rank = rank++;
                into[i] = row;
            }
            return into.Count;
        }

        double FinishedAtOf(ulong id)
        {
            int idx = FindIndex(id);
            return idx >= 0 ? entries[idx].FinishedAt : 0d;
        }

        static int Compare(in RaceStandingRow a, double aFinAt, in RaceStandingRow b, double bFinAt)
        {
            int statusOrder = StatusRank(a.Status).CompareTo(StatusRank(b.Status));
            if (statusOrder != 0) return statusOrder;
            if (a.Status == RacerStatus.Finished)
            {
                float dt = a.TimeSeconds - b.TimeSeconds;
                if (Mathf.Abs(dt) > 0.005f) return dt < 0f ? -1 : 1;
                int fin = aFinAt.CompareTo(bFinAt);
                if (fin != 0) return fin;
            }
            else if (a.Status == RacerStatus.Racing)
            {
                int t = a.TimeSeconds.CompareTo(b.TimeSeconds);
                if (t != 0) return t;
            }
            return a.Id.CompareTo(b.Id);
        }

        static int StatusRank(RacerStatus status) => status switch
        {
            RacerStatus.Finished => 0,
            RacerStatus.Racing => 1,
            _ => 2
        };
    }

    /// <summary>Shared multiplayer race facade wired between RaceCourses and NetSession.</summary>
    public static class FriendRace
    {
        public const float ResultLinger = 9f;

        static readonly RaceHeatBoard board = new();
        static string localMap = "";
        static int localCourse = -1;
        static double localStartTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            board.Clear();
            localMap = "";
            localCourse = -1;
            localStartTime = 0d;
        }

        /// <summary>Shared server clock while online, or local unscaled seconds alone.</summary>
        public static double ClockNow => LiftLine.SharedTime >= 0d ? LiftLine.SharedTime : Time.unscaledTimeAsDouble;

        public static int Version => board.Version;

        public static void LocalStarted(string map, int courseIndex)
        {
            double now = ClockNow;
            localMap = map ?? "";
            localCourse = courseIndex;
            localStartTime = now;
            ulong me = NetSession.LocalId;
            board.Start(me, localMap, courseIndex, now, now);
            Send(RaceEventKind.Started, 0, 0f);
        }

        public static void LocalMissed(int missed)
        {
            if (localCourse < 0) return;
            double now = ClockNow;
            board.Progress(NetSession.LocalId, localMap, localCourse, missed, now);
            Send(RaceEventKind.Progress, missed, 0f);
        }

        public static void LocalFinished(int missed, float finalTotal)
        {
            if (localCourse < 0) return;
            double now = ClockNow;
            board.Finish(NetSession.LocalId, localMap, localCourse, localStartTime, missed, finalTotal, now);
            Send(RaceEventKind.Finished, missed, finalTotal);
            localCourse = -1;
        }

        /// <summary>Re-sends an in-progress run so a friend joining or arriving on the map sees the active heat.</summary>
        public static void ResendActive()
        {
            if (!NetSession.Online || localCourse < 0) return;
            if (!board.TryGetRunning(NetSession.LocalId, out int course, out int missed) || course != localCourse) return;
            Send(RaceEventKind.Started, 0, 0f);
            if (missed > 0) Send(RaceEventKind.Progress, missed, 0f);
        }

        public static void LocalAbandoned()
        {
            if (localCourse < 0) return;
            double now = ClockNow;
            board.Abandon(NetSession.LocalId, localMap, localCourse, now);
            Send(RaceEventKind.Abandoned, 0, 0f);
            localCourse = -1;
        }

        public static void Receive(in RacePacket packet)
        {
            double now = ClockNow;
            string map = packet.Map.ToString();
            switch (packet.Kind)
            {
                case RaceEventKind.Started:
                    board.Start(packet.Sender, map, packet.CourseIndex, packet.StartTime, now);
                    break;
                case RaceEventKind.Progress:
                    board.Progress(packet.Sender, map, packet.CourseIndex, packet.Missed, now);
                    break;
                case RaceEventKind.Finished:
                    board.Finish(packet.Sender, map, packet.CourseIndex, packet.StartTime, packet.Missed, packet.FinalTotal, now);
                    break;
                case RaceEventKind.Abandoned:
                    board.Abandon(packet.Sender, map, packet.CourseIndex, now);
                    break;
            }
        }

        public static void Prune() => board.Prune(ClockNow);
        public static void Gone(ulong who) => board.Remove(who);
        public static void Forget()
        {
            board.Clear();
            localCourse = -1;
        }

        public static bool HasRunningFriends() => board.HasRunningFriends(NetSession.LocalId, ClockNow);

        public static int FillStandings(float localLiveOverride, List<RaceStandingRow> into) =>
            board.FillStandings(NetSession.LocalId, ClockNow, localLiveOverride, into);

        static void Send(RaceEventKind kind, int missed, float finalTotal)
        {
            if (!NetSession.Online) return;
            NetSession.Instance.SendRace(new RacePacket
            {
                Kind = kind,
                Sender = NetSession.LocalId,
                Map = new FixedString64Bytes(localMap),
                CourseIndex = localCourse,
                StartTime = localStartTime,
                Missed = missed,
                FinalTotal = finalTotal
            });
        }
    }
}
