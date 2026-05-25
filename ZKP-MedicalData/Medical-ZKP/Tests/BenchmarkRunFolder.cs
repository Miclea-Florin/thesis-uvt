using System;
using System.IO;

namespace Medical_ZKP.Tests;

public static class BenchmarkRunFolder
{
    private const string TimestampFormat = "yyyy-MM-dd_HH-mm";

    public static string Path { get; } = Initialize();

    private static string Initialize()
    {
        var repoTestResults = System.IO.Path.GetFullPath(
            System.IO.Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "..", "..", "..", "..", "..", "test_results"));

        var stamp = DateTime.Now.ToString(TimestampFormat);
        var dir = System.IO.Path.Combine(repoTestResults, stamp);
        Directory.CreateDirectory(dir);
        return dir;
    }
}
