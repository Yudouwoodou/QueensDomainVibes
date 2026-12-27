using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using QueensDomainVibes.Config;
using QueensDomainVibes.Core;
using QueensDomainVibes.Events;
using QueensDomainVibes.Platform;
using QueensDomainVibes.Transport;

namespace QueensDomainVibes;

public static class Program
{
    private const string Usage = """
        Usage: QueensDomainVibes [options]
          --config <path>   Settings file (default: QueensDomainVibes.config.json beside this program)
          --events <path>   Event file written by the game mod (default: %TEMP%\QueensDomainVibes-events.tsv)
          --no-hotkey       Do not use F9 to mute
        """;

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(10);
    private static readonly TimeSpan ConfigPollInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(4);

    public static int Main(string[] args)
    {
        string configPath = Path.Combine(AppContext.BaseDirectory, "QueensDomainVibes.config.json");
        // The Lua mod uses the TEMP variable. Path.GetTempPath can return the TMP folder instead.
        string tempFolder = Environment.GetEnvironmentVariable("TEMP") ?? Path.GetTempPath();
        string eventPath = Path.Combine(tempFolder, "QueensDomainVibes-events.tsv");
        bool useHotkey = true;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--config" when i + 1 < args.Length:
                    configPath = Path.GetFullPath(args[++i]);
                    break;
                case "--events" when i + 1 < args.Length:
                    eventPath = Path.GetFullPath(args[++i]);
                    break;
                case "--no-hotkey":
                    useHotkey = false;
                    break;
                default:
                    Console.Error.WriteLine(Usage);
                    return 2;
            }
        }

        using var exitRequested = new CancellationTokenSource();
        using var finished = new ManualResetEventSlim();
        PosixSignalRegistration[] signals =
        [
            // Ctrl+C, Ctrl+Break, closing the window, and Windows shutting down.
            .. new[] { PosixSignal.SIGINT, PosixSignal.SIGQUIT, PosixSignal.SIGHUP, PosixSignal.SIGTERM }.Select(signal =>
                PosixSignalRegistration.Create(signal, context =>
                {
                    context.Cancel = true;
                    exitRequested.Cancel();
                    // Windows ends the program when this returns after the window was closed, so let it stop first.
                    if (context.Signal is PosixSignal.SIGHUP or PosixSignal.SIGTERM)
                    {
                        finished.Wait(ExitTimeout);
                    }
                }))
        ];

        try
        {
            Run(configPath, eventPath, useHotkey ? new MuteHotkey() : null, exitRequested.Token);
            return 0;
        }
        finally
        {
            finished.Set();
            foreach (PosixSignalRegistration signal in signals)
            {
                signal.Dispose();
            }
        }
    }

    private static void Run(string configPath, string eventPath, MuteHotkey? hotkey, CancellationToken exit)
    {
        string version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
        using var console = new ConsoleLog();
        console.Write($"QueensDomainVibes {version}. Close this window or press Ctrl+C to exit" +
                      (hotkey != null ? ", F9 to mute." : "."));

        var configFile = new ConfigFileWatcher(configPath, console.Write);
        if (WaitForConfig(configFile, console, exit) is not { } config)
        {
            return;
        }

        console.Write($"Following {eventPath}");

        TimeSpan Clock() => Stopwatch.GetElapsedTime(0);
        using var events = new EventFileReader(eventPath, console.Write);
        using var client = new CowTipperClient(() => Volatile.Read(ref config).Port, version, console.Write);
        var scheduler = new StreamScheduler(client, Clock);
        var router = new SignalRouter(client, scheduler, config, Clock, console.Write);
        client.Start();

        string? shownStatus = null;
        TimeSpan nextConfigPoll = Clock() + ConfigPollInterval;
        while (!exit.IsCancellationRequested)
        {
            if (hotkey?.WasPressed() == true)
            {
                router.ToggleMute();
            }

            if (Clock() >= nextConfigPoll)
            {
                nextConfigPoll = Clock() + ConfigPollInterval;
                if (configFile.Poll() is { } changed)
                {
                    Volatile.Write(ref config, changed);
                    router.UpdateConfig(changed);
                }
            }

            foreach (GameEvent gameEvent in events.Poll())
            {
                router.Handle(gameEvent);
            }

            router.Tick();
            scheduler.Tick();

            string status = DescribeStatus(client.IsConnected, router);
            if (status != shownStatus)
            {
                shownStatus = status;
                console.Write(status);
            }

            exit.WaitHandle.WaitOne(PollInterval);
        }

        console.Write("Exiting");
    }

    /// <summary>
    /// Waits until the settings file is valid. Falling back to the defaults could be stronger than the user chose.
    /// </summary>
    private static ModConfig? WaitForConfig(ConfigFileWatcher configFile, ConsoleLog console, CancellationToken exit)
    {
        ModConfig? config = configFile.Poll();
        if (config == null)
        {
            console.Write("Waiting for a valid settings file. Fix it and save, and the program continues.");
        }

        while (config == null && !exit.WaitHandle.WaitOne(ConfigPollInterval))
        {
            config = configFile.Poll();
        }

        return config;
    }

    private static string DescribeStatus(bool connected, SignalRouter router)
    {
        string game = router.GameState switch
        {
            GameState.Playing => "playing",
            GameState.Paused => "paused",
            GameState.NoPlayer => "no player",
            _ => "not running"
        };
        return $"[CowTipper: {(connected ? "connected" : "not connected")}] [Game: {game}] " +
               $"[Vibration: {(router.Muted ? "MUTED" : "on")}]";
    }
}
