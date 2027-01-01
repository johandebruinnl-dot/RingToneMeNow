using System;
using System.Collections.Generic;

namespace RingToneMeNow.Core
{
    public sealed class AnalysisOptions
    {
        public double MinSeconds = 4;
        public double MaxSeconds = 29;
        public int MaxCandidates = 6;
        public double MaxSourceSeconds = 600;
    }

    public sealed class LoopCandidate
    {
        public int StartFrame { get; internal set; }
        public int EndFrame { get; internal set; }
        public double Score { get; internal set; }
        public double SeamScore { get; internal set; }
        public double StructureScore { get; internal set; }
        public double RhythmScore { get; internal set; }
        public int Beats { get; internal set; }
        /// <summary>Musical/rhythmic evidence only; a smooth sample seam cannot raise this confidence.</summary>
        public double Confidence { get; internal set; }
        public bool IsTentative { get; internal set; }
        public double TempoBpm { get; internal set; }
        public string Method { get; internal set; }
        public string Reason { get; internal set; }
        public double Duration(int sampleRate) => (double)(EndFrame - StartFrame) / sampleRate;
    }

    public sealed class AnalysisResult
    {
        public IReadOnlyList<LoopCandidate> Candidates { get; internal set; } = Array.Empty<LoopCandidate>();
        /// <summary>Source-frame bounds used by selection-only analysis; null for whole-source analysis.</summary>
        public int? RangeStartFrame { get; internal set; }
        public int? RangeEndFrame { get; internal set; }
        public double TempoBpm { get; internal set; }
        public double Confidence { get; internal set; }
        public string Summary { get; internal set; }
        public string Classification { get; internal set; } = "no-musical-evidence";
        public bool HasTentativeCandidates { get; internal set; }
    }
}
