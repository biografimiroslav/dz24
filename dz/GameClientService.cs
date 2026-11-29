namespace dz;

using System.IO;
using System.Net.Sockets;
using System.Text;

public class GameClientService
{
    private TcpClient? _client;
    private StreamReader? _reader;
    private StreamWriter? _writer;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private CancellationTokenSource? _cts;

    public event Action<string, char, string>? GameStarted;
    public event Action<string>? WaitingForOpponent;
    public event Action<string, char, string>? BoardUpdated;
    public event Action<string>? DrawOffered;
    public event Action<string>? DrawDeclined;
    public event Action<string, string>? GameOver;
    public event Action<string>? ErrorReceived;
    public event Action? Disconnected;

    public bool IsConnected => _client?.Connected ?? false;

    public async Task<bool> ConnectAsync(string ip, int port, string mode, string playerName)
    {
        try
        {
            Disconnect();

            _client = new TcpClient();
            await _client.ConnectAsync(ip, port);

            var stream = _client.GetStream();
            _reader = new StreamReader(stream, Encoding.UTF8);
            _writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };

            _cts = new CancellationTokenSource();
            _ = Task.Run(() => ReceiveLoopAsync(_cts.Token));

            await SendCommandAsync($"START:{mode}:{playerName}");
            return true;
        }
        catch
        {
            Disconnect();
            return false;
        }
    }

    public async Task SendMoveAsync(int cellIndex)
    {
        await SendCommandAsync($"MOVE:{cellIndex}");
    }

    public async Task SendOfferDrawAsync()
    {
        await SendCommandAsync("OFFER_DRAW");
    }

    public async Task SendDrawResponseAsync(bool accept)
    {
        await SendCommandAsync($"DRAW_RESPONSE:{(accept ? "ACCEPT" : "DECLINE")}");
    }

    public async Task SendSurrenderAsync()
    {
        await SendCommandAsync("SURRENDER");
    }

    private async Task SendCommandAsync(string command)
    {
        await _sendLock.WaitAsync();
        try
        {
            if (_writer != null && IsConnected)
            {
                await _writer.WriteLineAsync(command);
            }
        }
        catch
        {
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private async Task ReceiveLoopAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested && _reader != null)
            {
                string? line = await _reader.ReadLineAsync(token);
                if (line == null)
                {
                    break;
                }

                line = line.Trim();
                if (string.IsNullOrEmpty(line))
                {
                    continue;
                }

                ProcessServerMessage(line);
            }
        }
        catch
        {
        }
        finally
        {
            Disconnect();
            Disconnected?.Invoke();
        }
    }

    private void ProcessServerMessage(string message)
    {
        string[] parts = message.Split(':', 4);
        string cmd = parts[0].ToUpperInvariant();

        switch (cmd)
        {
            case "WAITING":
                if (parts.Length > 1)
                {
                    WaitingForOpponent?.Invoke(parts[1]);
                }
                break;

            case "GAME_START":
                if (parts.Length >= 4)
                {
                    string mode = parts[1];
                    char symbol = parts[2].Length > 0 ? parts[2][0] : 'X';
                    string opponent = parts[3];
                    GameStarted?.Invoke(mode, symbol, opponent);
                }
                break;

            case "BOARD":
                if (parts.Length >= 4)
                {
                    string board = parts[1];
                    char turn = parts[2].Length > 0 ? parts[2][0] : ' ';
                    string status = parts[3];
                    BoardUpdated?.Invoke(board, turn, status);
                }
                break;

            case "DRAW_OFFER":
                string fromUser = parts.Length > 1 ? parts[1] : "Суперник";
                DrawOffered?.Invoke(fromUser);
                break;

            case "DRAW_DECLINED":
                string declMsg = parts.Length > 1 ? parts[1] : "Суперник відхилив нічию";
                DrawDeclined?.Invoke(declMsg);
                break;

            case "GAME_OVER":
                if (parts.Length >= 3)
                {
                    string result = parts[1];
                    string reason = parts[2];
                    GameOver?.Invoke(result, reason);
                }
                break;

            case "ERROR":
                if (parts.Length > 1)
                {
                    ErrorReceived?.Invoke(parts[1]);
                }
                break;

            case "INFO":
                if (parts.Length > 1)
                {
                    ErrorReceived?.Invoke(parts[1]);
                }
                break;
        }
    }

    public void Disconnect()
    {
        try
        {
            _cts?.Cancel();
            _reader?.Dispose();
            _writer?.Dispose();
            _client?.Close();
        }
        catch
        {
        }
        finally
        {
            _client = null;
            _reader = null;
            _writer = null;
            _cts = null;
        }
    }
}
