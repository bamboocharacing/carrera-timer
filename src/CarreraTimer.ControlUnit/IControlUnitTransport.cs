using System.Diagnostics.CodeAnalysis;

namespace CarreraTimer.ControlUnit;

/// <summary>Exchanges raw frames with a Control Unit.</summary>
public interface IControlUnitTransport : IAsyncDisposable
{
    /// <exception cref="IOException">The connection was lost.</exception>
    Task SendAsync(byte[] frame, CancellationToken cancellationToken);

    /// <summary>Waits for the next notification.</summary>
    /// <exception cref="IOException">The connection was lost.</exception>
    ValueTask<byte[]> ReceiveAsync(CancellationToken cancellationToken);

    /// <summary>Returns a notification that has already arrived, if there is one.</summary>
    bool TryReceive([NotNullWhen(true)] out byte[]? frame);
}
