using System;
using System.Collections.Generic;
using System.Linq;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;

namespace RGB.NET.Benchmarks;

public static class Program
{
    #region Constants

    // fails the run if a benchmark allocates or doesn't run, every benchmark here is meant to allocate nothing
    private const string ALLOCATION_GATE_ARG = "--allocation-gate";

    #endregion

    #region Methods

    public static int Main(string[] args)
    {
        bool allocationGate = args.Contains(ALLOCATION_GATE_ARG);

        IEnumerable<Summary> summaries = BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run([.. args.Where(x => x != ALLOCATION_GATE_ARG)]);
        if (!allocationGate)
            return 0;

        return CheckAllocations([.. summaries]) ? 0 : 1;
    }

    private static bool CheckAllocations(Summary[] summaries)
    {
        List<string> failures = [];
        int count = 0;

        foreach (Summary summary in summaries)
        {
            if (summary.HasCriticalValidationErrors)
                failures.Add($"{summary.Title}: validation failed");

            foreach (BenchmarkCase benchmarkCase in summary.BenchmarksCases)
            {
                count++;
                string name = benchmarkCase.DisplayInfo;

                BenchmarkReport? report = summary[benchmarkCase];
                if ((report == null) || !report.Success)
                {
                    failures.Add($"{name}: did not run");
                    continue;
                }

                long? allocated = report.GcStats.GetBytesAllocatedPerOperation(benchmarkCase);
                if (allocated == null)
                    failures.Add($"{name}: no allocation data");
                else if (allocated > 0)
                    failures.Add($"{name}: allocates {allocated} B per operation");
            }
        }

        if (count == 0)
            failures.Add("no benchmark ran");

        Console.WriteLine();
        if (failures.Count == 0)
        {
            Console.WriteLine($"Allocation gate passed: {count} benchmarks allocate 0 B.");
            return true;
        }

        Console.WriteLine($"Allocation gate failed ({failures.Count}):");
        foreach (string failure in failures)
            Console.WriteLine($"  {failure}");

        return false;
    }

    #endregion
}
