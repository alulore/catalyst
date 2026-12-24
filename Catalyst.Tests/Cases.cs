using System.Text;
using Shouldly;

namespace Catalyst.Tests;

/// <summary>Runs one check over a table of rows and reports every row that fails, not only the first.</summary>
internal static class Cases
{
    public static void Each<T>(Action<T> check, T[] rows) => Run(rows, check);

    public static void Each<T1, T2>(Action<T1, T2> check, (T1, T2)[] rows) =>
        Run(rows, row => check(row.Item1, row.Item2));

    public static void Each<T1, T2, T3>(Action<T1, T2, T3> check, (T1, T2, T3)[] rows) =>
        Run(rows, row => check(row.Item1, row.Item2, row.Item3));

    public static void Each<T1, T2, T3, T4>(
        Action<T1, T2, T3, T4> check,
        (T1, T2, T3, T4)[] rows
    ) => Run(rows, row => check(row.Item1, row.Item2, row.Item3, row.Item4));

    public static void Each<T1, T2, T3, T4, T5>(
        Action<T1, T2, T3, T4, T5> check,
        (T1, T2, T3, T4, T5)[] rows
    ) => Run(rows, row => check(row.Item1, row.Item2, row.Item3, row.Item4, row.Item5));

    public static void Each<T1, T2, T3, T4, T5, T6>(
        Action<T1, T2, T3, T4, T5, T6> check,
        (T1, T2, T3, T4, T5, T6)[] rows
    ) => Run(rows, row => check(row.Item1, row.Item2, row.Item3, row.Item4, row.Item5, row.Item6));

    public static void Each<T1, T2, T3, T4, T5, T6, T7>(
        Action<T1, T2, T3, T4, T5, T6, T7> check,
        (T1, T2, T3, T4, T5, T6, T7)[] rows
    ) =>
        Run(rows, row =>
            check(row.Item1, row.Item2, row.Item3, row.Item4, row.Item5, row.Item6, row.Item7)
        );

    private static void Run<T>(T[] rows, Action<T> check)
    {
        StringBuilder failures = new();
        foreach (T row in rows)
        {
            Exception? failure = Record.Exception(() => check(row));
            if (failure is not null)
            {
                failures.Append("Row ").Append(row).Append(": ").AppendLine(failure.Message);
            }
        }

        rows.ShouldNotBeEmpty();
        failures.ToString().ShouldBeEmpty();
    }
}
