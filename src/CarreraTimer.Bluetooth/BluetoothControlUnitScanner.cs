using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;

namespace CarreraTimer.Bluetooth;

public sealed record BluetoothControlUnit(ulong Address, BluetoothAddressType AddressType);

public static class BluetoothControlUnitScanner
{
    private const string DeviceName = "Control_Unit";

    /// <summary>Returns the first Control Unit found, or null if none is found in time.</summary>
    /// <exception cref="IOException">Bluetooth is not available.</exception>
    public static async Task<BluetoothControlUnit?> FindAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        var found = new TaskCompletionSource<BluetoothControlUnit>(TaskCreationOptions.RunContinuationsAsynchronously);
        var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };

        watcher.Received += (_, args) =>
        {
            if (args.Advertisement.LocalName == DeviceName
                || args.Advertisement.ServiceUuids.Contains(BluetoothTransport.ServiceUuid))
            {
                found.TrySetResult(new BluetoothControlUnit(args.BluetoothAddress, args.BluetoothAddressType));
            }
        };
        watcher.Stopped += (_, args) =>
        {
            if (args.Error != BluetoothError.Success)
                found.TrySetException(new IOException($"Bluetooth scan failed: {args.Error}. Is Bluetooth turned on?"));
        };

        watcher.Start();
        try
        {
            return await found.Task.WaitAsync(timeout, cancellationToken);
        }
        catch (TimeoutException)
        {
            return null;
        }
        finally
        {
            watcher.Stop();
        }
    }
}
