using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Channels;
using CarreraTimer.ControlUnit;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;

namespace CarreraTimer.Bluetooth;

/// <summary>Connects to a Control Unit through Carrera AppConnect.</summary>
public sealed class BluetoothTransport : IControlUnitTransport
{
    internal static readonly Guid ServiceUuid = new("39df7777-b1b4-b90b-57f1-7144ae4e4a6a");
    private static readonly Guid OutputUuid = new("39df8888-b1b4-b90b-57f1-7144ae4e4a6a");
    private static readonly Guid NotifyUuid = new("39df9999-b1b4-b90b-57f1-7144ae4e4a6a");

    private readonly Channel<byte[]> _notifications = Channel.CreateUnbounded<byte[]>();
    private readonly BluetoothLEDevice _device;
    private GattSession? _session;
    private GattDeviceService? _service;
    private GattCharacteristic? _output;
    private GattCharacteristic? _notify;
    private GattWriteOption _writeOption;

    private BluetoothTransport(BluetoothLEDevice device) => _device = device;

    /// <exception cref="IOException">The connection could not be established.</exception>
    public static async Task<BluetoothTransport> ConnectAsync(
        BluetoothControlUnit controlUnit, CancellationToken cancellationToken)
    {
        var device = await BluetoothLEDevice
            .FromBluetoothAddressAsync(controlUnit.Address, controlUnit.AddressType)
            .AsTask(cancellationToken)
            ?? throw new IOException("The Control Unit is no longer available.");

        var transport = new BluetoothTransport(device);
        try
        {
            await transport.InitializeAsync(cancellationToken);
            return transport;
        }
        catch (Exception ex)
        {
            await transport.DisposeAsync();
            if (ex is IOException or OperationCanceledException)
                throw;
            throw new IOException($"Could not connect to the Control Unit: {ex.Message}", ex);
        }
    }

    public async Task SendAsync(byte[] frame, CancellationToken cancellationToken)
    {
        GattCommunicationStatus status;
        try
        {
            status = await _output!.WriteValueAsync(frame.AsBuffer(), _writeOption).AsTask(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new IOException($"Sending failed: {ex.Message}", ex);
        }

        RequireSuccess(status, "Sending");
    }

    public async ValueTask<byte[]> ReceiveAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _notifications.Reader.ReadAsync(cancellationToken);
        }
        catch (ChannelClosedException ex)
        {
            throw new IOException("The connection to the Control Unit was lost.", ex);
        }
    }

    public bool TryReceive([NotNullWhen(true)] out byte[]? frame) => _notifications.Reader.TryRead(out frame);

    public ValueTask DisposeAsync()
    {
        _device.ConnectionStatusChanged -= OnConnectionStatusChanged;
        if (_notify is not null)
            _notify.ValueChanged -= OnValueChanged;
        _notifications.Writer.TryComplete();

        // Windows only disconnects once the service, session and device are all released.
        _service?.Dispose();
        _session?.Dispose();
        _device.Dispose();
        return ValueTask.CompletedTask;
    }

    private async Task InitializeAsync(CancellationToken cancellationToken)
    {
        _session = await GattSession.FromDeviceIdAsync(_device.BluetoothDeviceId).AsTask(cancellationToken);
        _session.MaintainConnection = true;

        var services = await _device
            .GetGattServicesForUuidAsync(ServiceUuid, BluetoothCacheMode.Uncached)
            .AsTask(cancellationToken);
        RequireSuccess(services.Status, "Finding the AppConnect service");
        _service = services.Services.FirstOrDefault()
            ?? throw new IOException("The device has no AppConnect service.");

        _output = await GetCharacteristicAsync(_service, OutputUuid, cancellationToken);
        _writeOption = _output.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Write)
            ? GattWriteOption.WriteWithResponse
            : GattWriteOption.WriteWithoutResponse;

        _notify = await GetCharacteristicAsync(_service, NotifyUuid, cancellationToken);
        _notify.ValueChanged += OnValueChanged;
        var status = await _notify
            .WriteClientCharacteristicConfigurationDescriptorAsync(
                GattClientCharacteristicConfigurationDescriptorValue.Notify)
            .AsTask(cancellationToken);
        RequireSuccess(status, "Enabling notifications");

        _device.ConnectionStatusChanged += OnConnectionStatusChanged;
        if (_device.ConnectionStatus == BluetoothConnectionStatus.Disconnected)
            throw new IOException("The connection was lost while connecting.");
    }

    private static async Task<GattCharacteristic> GetCharacteristicAsync(
        GattDeviceService service, Guid uuid, CancellationToken cancellationToken)
    {
        var result = await service
            .GetCharacteristicsForUuidAsync(uuid, BluetoothCacheMode.Uncached)
            .AsTask(cancellationToken);
        RequireSuccess(result.Status, $"Finding characteristic {uuid}");
        return result.Characteristics.FirstOrDefault()
            ?? throw new IOException($"The device has no characteristic {uuid}.");
    }

    private void OnValueChanged(GattCharacteristic sender, GattValueChangedEventArgs args) =>
        _notifications.Writer.TryWrite(args.CharacteristicValue.ToArray());

    private void OnConnectionStatusChanged(BluetoothLEDevice sender, object args)
    {
        if (sender.ConnectionStatus == BluetoothConnectionStatus.Disconnected)
            _notifications.Writer.TryComplete();
    }

    private static void RequireSuccess(GattCommunicationStatus status, string action)
    {
        if (status != GattCommunicationStatus.Success)
            throw new IOException($"{action} failed: {status}.");
    }
}
