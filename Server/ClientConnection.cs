namespace Server;

using System.Net.Sockets;

public class ClientConnection
{
    private readonly TcpClient _client;
    private readonly StreamReader _reader;
    private readonly StreamWriter _writer;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public string Name { get; set; } = string.Empty;
    public char PlayerSymbol { get; set; } = ' ';
    public GameSession? Session { get; set; }
    public bool IsConnected => _client.Connected;

    public ClientConnection(TcpClient client)
    {
        _client = client;
        var stream = _client.GetStream();
        _reader = new StreamReader(stream, System.Text.Encoding.UTF8);
        _writer = new StreamWriter(stream, System.Text.Encoding.UTF8) { AutoFlush = true };
    }

    public async Task<string?> ReadLineAsync()
    {
        try
        {
            return await _reader.ReadLineAsync();
        }
        catch
        {
            return null;
        }
    }

    public async Task SendAsync(string message)
    {
        await _writeLock.WaitAsync();
        try
        {
            if (_client.Connected)
            {
                await _writer.WriteLineAsync(message);
            }
        }
        catch
        {
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public void Close()
    {
        try
        {
            _reader.Dispose();
            _writer.Dispose();
            _client.Close();
        }
        catch
        {
        }
    }
}
