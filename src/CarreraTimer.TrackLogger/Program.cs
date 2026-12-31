using System.Globalization;
using CarreraTimer.Bluetooth;
using CarreraTimer.ControlUnit;
using CarreraTimer.TrackLogger;

const string Usage = """
    Logs everything a Carrera Control Unit reports. It only reads and never changes settings.

    Usage: CarreraTimer.TrackLogger [--simulate] [--log <file>]

      --simulate    Use a simulated track instead of Bluetooth.
      --log <file>  Log file to create. Default: logs\track-<date>-<time>.log
    """;

var simulate = false;
var logPath = Path.Combine("logs", $"track-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.log");
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--simulate":
            simulate = true;
            break;
        case "--log" when i + 1 < args.Length:
            logPath = args[++i];
            break;
        case "--help" or "-h":
            Console.WriteLine(Usage);
            return 0;
        default:
            Console.Error.WriteLine($"Invalid argument: {args[i]}\n\n{Usage}");
            return 1;
    }
}

logPath = Path.GetFullPath(logPath);
if (File.Exists(logPath))
{
    Console.Error.WriteLine($"The log file already exists: {logPath}");
    return 1;
}

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    stop.Cancel();
};

using var log = new EventLog(logPath);
var reporter = new TrackEventReporter(log);
Console.WriteLine($"Logging to {logPath}");
Console.WriteLine("Type a note and press Enter to add it to the log. Type q to quit.\n");
new Thread(ReadNotes) { IsBackground = true }.Start();

try
{
    while (true)
    {
        try
        {
            await using var transport = await ConnectAsync(stop.Token);
            if (transport is not null)
                await LogEventsAsync(transport, stop.Token);
        }
        catch (IOException ex)
        {
            log.Write("ERROR", ex.Message);
            await Task.Delay(TimeSpan.FromSeconds(2), stop.Token);
        }
    }
}
catch (OperationCanceledException) when (stop.IsCancellationRequested)
{
}

reporter.WriteSummary();
Console.WriteLine($"\nLog saved to {logPath}");
return 0;

async Task<IControlUnitTransport?> ConnectAsync(CancellationToken cancellationToken)
{
    if (simulate)
    {
        log.Write("CONNECT", "Using the simulated track");
        return new SimulatedTransport(TimeProvider.System);
    }

    log.Write("SCAN", "Looking for a Control Unit");
    var controlUnit = await BluetoothControlUnitScanner.FindAsync(TimeSpan.FromSeconds(15), cancellationToken);
    if (controlUnit is null)
    {
        log.Write("SCAN", "None found. Check that the track is on, AppConnect is plugged in and no other app is connected");
        return null;
    }

    log.Write("CONNECT", "Control Unit found, connecting");
    return await BluetoothTransport.ConnectAsync(controlUnit, cancellationToken);
}

async Task LogEventsAsync(IControlUnitTransport transport, CancellationToken cancellationToken)
{
    const int MaximumTimeouts = 5;

    var client = new ControlUnitClient(transport);
    client.UnexpectedFrame += frame => log.Write("UNKNOWN", "Unexpected message", frame);
    reporter.OnConnected();

    var timeouts = 0;
    var versionKnown = false;
    while (true)
    {
        try
        {
            if (!versionKnown)
            {
                log.Write("CONNECT", $"Connected, firmware version {await client.GetVersionAsync(cancellationToken)}");
                versionKnown = true;
            }

            var received = await client.PollAsync(cancellationToken);
            timeouts = 0;
            reporter.Report(received);

            // A status means no event is waiting. Timestamps come from the Control Unit, so pausing costs no accuracy.
            if (received.Message is StatusMessage)
                await Task.Delay(20, cancellationToken);
        }
        catch (InvalidFrameException ex)
        {
            log.Write("ERROR", ex.Message, ex.Frame);
        }
        catch (TimeoutException ex)
        {
            log.Write("ERROR", ex.Message);
            if (++timeouts >= MaximumTimeouts)
                throw new IOException("The Control Unit stopped answering. Reconnecting.", ex);
        }
    }
}

void ReadNotes()
{
    while (Console.ReadLine() is { } line)
    {
        line = line.Trim();
        if (line.Equals("q", StringComparison.OrdinalIgnoreCase))
        {
            stop.Cancel();
            return;
        }

        if (line.Length > 0)
            log.Write("NOTE", line);
    }
}
