using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace UltraPlusManager.Linux.Services;

/// <summary>
/// IPC bridge for toggling the overlay window via an external hotkey. Wayland compositors
/// (including Hyprland) don't let apps register global hotkeys directly the way Windows's
/// RegisterHotKey does - the standard workaround is a compositor-level keybind that runs a
/// command, which here means invoking this same executable with --toggle-overlay. That's a
/// separate process, so it can't call into the running GUI instance directly; instead it
/// connects to a Unix domain socket the running instance listens on and sends a short
/// "toggle" message.
/// </summary>
public class OverlayHotkeyService
{
    private const string ToggleMessage = "toggle";

    private static string SocketPath => Path.Combine(
        Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") ?? Path.GetTempPath(),
        "ultraplus-manager-overlay.sock");

    private Socket? _listener;
    private CancellationTokenSource? _cts;

    /// <summary>Starts listening for toggle requests. Safe to call again; replaces any previous listener.</summary>
    public void StartListening(Action onToggleRequested)
    {
        StopListening();

        var socketPath = SocketPath;
        try { File.Delete(socketPath); } catch { /* fine if it didn't exist */ }

        try
        {
            _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            _listener.Bind(new UnixDomainSocketEndPoint(socketPath));
            _listener.Listen(4);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"OverlayHotkeyService: failed to start listening: {ex.Message}");
            return;
        }

        _cts = new CancellationTokenSource();
        var listener = _listener;
        var token = _cts.Token;

        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var client = await listener.AcceptAsync(token);
                    var buffer = new byte[16];
                    var read = await client.ReceiveAsync(buffer, SocketFlags.None, token);
                    if (Encoding.UTF8.GetString(buffer, 0, read) == ToggleMessage)
                        onToggleRequested();
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"OverlayHotkeyService: connection error: {ex.Message}");
                }
            }
        }, token);
    }

    public void StopListening()
    {
        _cts?.Cancel();
        _cts = null;
        _listener?.Dispose();
        _listener = null;
    }

    /// <summary>
    /// Called from a fresh process invocation (--toggle-overlay). Connects to the running
    /// instance's socket and sends the toggle message. Returns false if no instance is
    /// listening (app not running, or the overlay hotkey is disabled).
    /// </summary>
    public static bool SendToggleRequest()
    {
        try
        {
            using var client = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            client.Connect(new UnixDomainSocketEndPoint(SocketPath));
            client.Send(Encoding.UTF8.GetBytes(ToggleMessage));
            return true;
        }
        catch
        {
            return false;
        }
    }
}
