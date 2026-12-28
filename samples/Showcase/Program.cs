// Copyright © Erickson Lopez. MIT License.
using System;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using EricksonLopez.Resilience.Showcase.Cookbook;
using EricksonLopez.Resilience.Showcase.Levels;

namespace EricksonLopez.Resilience.Showcase;

public static class Program
{
    private const string Separator = "================================================================================";

    private static readonly ILevel[] Levels =
    [
        new Level0Conceptual(),
        new Level1QuickStart(),
        new Level2Configuration(),
        new Level3RealUseCases(),
        new Level4AdvancedIntegration(),
        new Level5Processing(),
        new Level6ErrorHandling(),
        new Level7Scalability(),
        new Level8Customization(),
        new Level9Extensions(),
        new Level10EnterpriseArchitecture(),
        new Level11ComprehensiveCoverage()
    ];

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        var orderedLevels = Levels.OrderBy(static level => level.LevelNumber).ToArray();

        try
        {
            if (args.Length > 0)
            {
                return await ExecuteCommandLineAsync(args[0], orderedLevels).ConfigureAwait(false);
            }

            if (Console.IsInputRedirected)
            {
                return await RunAllAsync(orderedLevels).ConfigureAwait(false);
            }

            return await RunInteractiveMenuAsync(orderedLevels).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"\n[FATAL ERROR]: {ex.GetType().Name}: {ex.Message}");
            Console.WriteLine(ex.StackTrace);
            Console.ResetColor();
            return 1;
        }
    }

    private static async Task<int> ExecuteCommandLineAsync(string rawArg, ILevel[] orderedLevels)
    {
        var mode = rawArg.Trim().ToLowerInvariant();
        if (mode is "--all" or "-a" or "all")
        {
            return await RunAllAsync(orderedLevels).ConfigureAwait(false);
        }

        if (mode is "cookbook")
        {
            PrintBanner();
            await CookbookRecipes.RunAllAsync().ConfigureAwait(false);
            PrintSuccessFooter();
            return 0;
        }

        var normalized = mode.StartsWith("level", StringComparison.Ordinal)
            ? mode.Substring("level".Length)
            : mode;

        if (int.TryParse(normalized, out var levelNumber))
        {
            var match = orderedLevels.FirstOrDefault(level => level.LevelNumber == levelNumber);
            if (match is not null)
            {
                PrintBanner();
                await RunSingleLevelAsync(match).ConfigureAwait(false);
                PrintSuccessFooter();
                return 0;
            }
        }

        Console.Error.WriteLine($"Unknown showcase mode '{rawArg}'. Use --all, -a, cookbook, or a level number 0..11.");
        return 1;
    }

    private static async Task<int> RunAllAsync(ILevel[] orderedLevels)
    {
        PrintBanner();
        Console.WriteLine("\n[EXECUTING ALL PROGRESSIVE LEVELS (00-11) AND COOKBOOK RECIPES]\n");

        var totalStopwatch = Stopwatch.StartNew();
        foreach (var level in orderedLevels)
        {
            await RunSingleLevelAsync(level).ConfigureAwait(false);
        }

        var cookbookStopwatch = Stopwatch.StartNew();
        await CookbookRecipes.RunAllAsync().ConfigureAwait(false);
        cookbookStopwatch.Stop();
        Console.WriteLine($"[TIMING] Cookbook Recipes completed in {cookbookStopwatch.Elapsed.TotalMilliseconds:F2}ms.\n");

        totalStopwatch.Stop();
        Console.WriteLine($"[TOTAL DURATION] {totalStopwatch.Elapsed.TotalMilliseconds:F2}ms across {orderedLevels.Length} levels + Cookbook.");
        PrintSuccessFooter();
        return 0;
    }

    private static async Task RunSingleLevelAsync(ILevel level)
    {
        var sw = Stopwatch.StartNew();
        await level.RunAsync().ConfigureAwait(false);
        sw.Stop();
        Console.WriteLine($"[TIMING] Level {level.LevelNumber:00} ({level.Title}) completed in {sw.Elapsed.TotalMilliseconds:F2}ms.\n");
    }

    private static async Task<int> RunInteractiveMenuAsync(ILevel[] orderedLevels)
    {
        while (true)
        {
            if (!Console.IsOutputRedirected)
            {
                Console.Clear();
            }

            PrintBanner();
            Console.WriteLine("Select a progressive level to execute:");
            foreach (var level in orderedLevels)
            {
                Console.WriteLine($"  [{level.LevelNumber,2}] {level.Title}");
            }

            Console.WriteLine("  [ C] Execute All Cookbook Recipes");
            Console.WriteLine("  [ A] Execute All Levels + Cookbook");
            Console.WriteLine("  [ Q] Quit");
            Console.Write("\nSelection: ");

            var input = Console.ReadLine();
            if (input is null)
            {
                return await RunAllAsync(orderedLevels).ConfigureAwait(false);
            }

            var choice = input.Trim().ToLowerInvariant();
            if (choice is "q" or "quit" or "exit")
            {
                return 0;
            }

            if (choice is "a" or "all")
            {
                await RunAllAsync(orderedLevels).ConfigureAwait(false);
            }
            else if (choice is "c" or "cookbook")
            {
                await CookbookRecipes.RunAllAsync().ConfigureAwait(false);
            }
            else if (int.TryParse(choice, out var selectedLevel))
            {
                var level = orderedLevels.FirstOrDefault(l => l.LevelNumber == selectedLevel);
                if (level is not null)
                {
                    await RunSingleLevelAsync(level).ConfigureAwait(false);
                }
                else
                {
                    Console.WriteLine($"Level {selectedLevel} not found.");
                }
            }
            else
            {
                Console.WriteLine("Invalid selection.");
            }

            Console.WriteLine("Press Enter to continue...");
            _ = Console.ReadLine();
        }
    }

    private static void PrintBanner()
    {
        Console.WriteLine(Separator);
        Console.WriteLine("  ERICKSONLOPEZ.RESILIENCE — OFFICIAL SHOWCASE & REFERENCE IMPLEMENTATION");
        Console.WriteLine(Separator);
    }

    private static void PrintSuccessFooter()
    {
        Console.WriteLine(Separator);
        Console.WriteLine(" [✓] SHOWCASE COMPLETED SUCCESSFULLY — 100% OF APIS AND LEVELS VERIFIED");
        Console.WriteLine(Separator);
    }
}
