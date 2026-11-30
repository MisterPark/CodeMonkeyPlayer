using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace CodeMonkeyPlayer
{
    public sealed class VideoMetadata
    {
        public int Version { get; set; } = 1;
        public string Name { get; set; }
        public string FilePath { get; set; }
        public string Thumbnail { get; set; }
        public string Comment { get; set; } = "";
        private List<string> performers = new List<string>();
        public List<string> Performers
        {
            get => performers;
            set => performers = (value ?? new List<string>()).Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }
        public static List<string> ParsePerformers(string text) => (text ?? "").Split(new[] { ',', ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        private decimal? faceScore, bodyScore;
        private string country = "알 수 없음";
        public decimal? FaceScore { get => faceScore; set => faceScore = ClampRating(value); }
        public decimal? BodyScore { get => bodyScore; set => bodyScore = ClampRating(value); }
        public string Country { get => country; set => country = string.IsNullOrWhiteSpace(value) ? "알 수 없음" : value.Trim(); }
        private static decimal? ClampRating(decimal? value) => value.HasValue ? Math.Max(0m, Math.Min(10m, value.Value)) : (decimal?)null;
        public List<DateTime> WatchHistoryUtc { get; set; } = new List<DateTime>();
        public int PlayCount => WatchHistoryUtc.Count;
        public double Score => ScoreAt(DateTime.UtcNow);
        public double ScoreAt(DateTime now)
        {
            double rating = 2 * (double)(FaceScore ?? 0m) + 2 * (double)(BodyScore ?? 0m);
            if (PlayCount == 0) return Math.Round(rating, 2);
            double days = Math.Max(0, (now - WatchHistoryUtc.Max()).TotalDays);
            return Math.Round(10 * Math.Log(1 + PlayCount, 2)
                + 5 * WatchHistoryUtc.Count(t => t <= now && t >= now.AddDays(-7))
                + 30 * Math.Exp(-days / 7) + rating, 2);
        }
    }

    public sealed class MetadataStore
    {
        public string Root { get; }
        public MetadataStore(string root) { Root = Path.GetFullPath(root); }
        public static bool IsVideo(string path) => new[] { ".mp4", ".m4v", ".avi", ".wmv", ".mkv", ".mov", ".mpg", ".mpeg", ".webm" }.Contains(Path.GetExtension(path).ToLowerInvariant());
        public string Id(string path)
        {
            using (var hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant()))).Replace("-", "");
        }
        public string MetadataPath(string path) => Path.Combine(Root, Id(path) + ".json");
        private JavaScriptSerializer json => new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        public VideoMetadata Read(string path)
        {
            string full = Path.GetFullPath(path), file = MetadataPath(full);
            if (!File.Exists(file)) return new VideoMetadata { Name = Path.GetFileName(full), FilePath = full };
            var value = json.Deserialize<VideoMetadata>(File.ReadAllText(file, Encoding.UTF8));
            if (value == null || value.WatchHistoryUtc == null) throw new InvalidDataException("메타데이터 형식 오류: " + file);
            value.FilePath = full;
            return value;
        }
        public void Save(VideoMetadata value) { value.Performers = value.Performers; Write(MetadataPath(value.FilePath), json.Serialize(value)); }
        private void Write(string path, string text)
        {
            Directory.CreateDirectory(Root);
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, text, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
                else File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        public VideoMetadata RecordWatch(string path, DateTime utc)
        {
            var value = Read(path);
            value.WatchHistoryUtc.Add(utc.ToUniversalTime());
            Save(value);
            return value;
        }
        public List<string> ReadFolders()
        {
            string file = Path.Combine(Root, "folders.json");
            return File.Exists(file) ? json.Deserialize<List<string>>(File.ReadAllText(file)) ?? new List<string>() : new List<string>();
        }
        public void SaveFolders(IEnumerable<string> folders) => Write(Path.Combine(Root, "folders.json"), json.Serialize(folders.ToArray()));
        public string ThumbnailPath(VideoMetadata value)
        {
            // Metadata never grants access to arbitrary images outside its own folder.
            return string.IsNullOrEmpty(value.Thumbnail) ? null : Path.Combine(Root, Path.GetFileName(value.Thumbnail));
        }
    }
}
