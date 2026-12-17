using System;

namespace PddTest.Core.Storage
{
    public sealed class AnswerRecord
    {
        public long AttemptId { get; set; }
        public string Mode { get; set; } = "";
        public string QuestionId { get; set; } = "";
        public int Chosen { get; set; }
        public bool Correct { get; set; }
        public DateTime AnsweredAtUtc { get; set; }
    }

    public sealed class AttemptRecord
    {
        public long Id { get; set; }
        public string Mode { get; set; } = "";
        public string Status { get; set; } = "";
        public DateTime StartedAtUtc { get; set; }
        public DateTime? FinishedAtUtc { get; set; }
        public int Total { get; set; }
        public int Correct { get; set; }
        public double? Percent { get; set; }
        public bool? Passed { get; set; }
        public double? DurationSeconds { get; set; }
        public string? StateJson { get; set; }
    }

    public enum MediaKind
    {
        Image,
        Video,
    }

    public sealed class MediaItem
    {
        public long Id { get; set; }
        public string Sha256 { get; set; } = "";
        public MediaKind Kind { get; set; }

        /// <summary>Lower-case extension with dot, e.g. ".png".</summary>
        public string Ext { get; set; } = "";

        /// <summary>Original file name without folder. Shown only in the media library, never in a question.</summary>
        public string OriginalName { get; set; } = "";

        public long Size { get; set; }
        public long? DurationMs { get; set; }
        public int? Width { get; set; }
        public int? Height { get; set; }
        public DateTime AddedAtUtc { get; set; }

        public string FileName => Sha256 + Ext;
    }

    public sealed class QuestionMediaLink
    {
        public string QuestionId { get; set; } = "";
        public long MediaId { get; set; }
        public int Position { get; set; }
        public string Caption { get; set; } = "";
    }

    public sealed class NoteRecord
    {
        public string QuestionId { get; set; } = "";
        public string Text { get; set; } = "";
        public DateTime UpdatedAtUtc { get; set; }
    }
}
