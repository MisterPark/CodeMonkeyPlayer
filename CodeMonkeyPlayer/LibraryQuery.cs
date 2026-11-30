using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CodeMonkeyPlayer
{
    public enum LibrarySort { FileName, Score, PlayCount, Name, LastWatched, FaceScore, BodyScore, Country, Performers, FilePath, Comment }

    public static class LibraryQuery
    {
        public static List<VideoMetadata> Select(IEnumerable<VideoMetadata> source, LibrarySort sort, bool descending,
            DateTime now, string performer = null, bool unassigned = false)
        {
            var rows = source.Where(x => (!unassigned || x.Performers.Count == 0)
                && (string.IsNullOrEmpty(performer) || x.Performers.Contains(performer, StringComparer.OrdinalIgnoreCase))).ToList();
            Func<VideoMetadata, IComparable> key = x =>
            {
                switch (sort)
                {
                    case LibrarySort.Score: return x.ScoreAt(now);
                    case LibrarySort.PlayCount: return x.PlayCount;
                    case LibrarySort.Name: return x.Name;
                    case LibrarySort.LastWatched: return x.PlayCount == 0 ? null : (IComparable)x.WatchHistoryUtc.Max();
                    case LibrarySort.FaceScore: return x.FaceScore;
                    case LibrarySort.BodyScore: return x.BodyScore;
                    case LibrarySort.Country: return x.Country;
                    case LibrarySort.Performers: return x.Performers.Count == 0 ? null : string.Join(", ", x.Performers.OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase));
                    case LibrarySort.FilePath: return x.FilePath;
                    case LibrarySort.Comment: return x.Comment;
                    default: return Path.GetFileName(x.FilePath);
                }
            };
            // Compute time-dependent scores once per sort, using one shared instant.
            var keys = rows.ToDictionary(x => x, key);
            rows.Sort((a, b) =>
            {
                var left = keys[a]; var right = keys[b];
                if (left == null && right != null) return 1;
                if (left != null && right == null) return -1;
                int result = left == null ? 0 : left is string ? StringComparer.CurrentCultureIgnoreCase.Compare((string)left, (string)right) : left.CompareTo(right);
                if (result != 0) return descending ? -Math.Sign(result) : Math.Sign(result);
                return StringComparer.OrdinalIgnoreCase.Compare(a.FilePath, b.FilePath);
            });
            return rows;
        }
    }
}
