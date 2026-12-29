using BenchmarkDotNet.Running;

namespace Pagelet.Perf.Tests;

public static class Program
{
    // dotnet run -c Release --project tests/Pagelet.Perf.Tests -- --filter *
    public static void Main(string[] args) => BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args);
}