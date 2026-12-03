using System;

namespace T2TOnline.Core.Tests.Bench;

/// <summary>
/// A test that runs only when <c>T2T_BENCH_STREAM</c> names a recording (xunit 2 can't skip at run time, so the attribute
/// sets the skip reason itself): recordings are game-derived and never enter the repository.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class BenchRecordingFactAttribute : FactAttribute
{
    public BenchRecordingFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(BenchTable.StreamVariable)))
        {
            Skip = $"Set {BenchTable.StreamVariable} to a .t2tstream file to bench a real recording.";
        }
    }
}
