namespace Server;

using System.Net;
using System.Net.Sockets;

public class Program
{
    private static readonly Queue<ClientConnection> WaitingQueue = new();
    private static readonly object QueueLock = new();

    public static async Task Main(string[] args)
    {
        int port = 9005;
        if (args.Length > 0 && int.TryParse(args[0], out int customPort))
        {
            port = customPort;
        }

        var listener = new TcpListener(IPAddress.Any, port);
        listener.Start();
        Console.WriteLine($"Сервер 'Хрестики-Нолики' запущено на порту {port}...");

        while (true)
        {
            try
            {
                var tcpClient = await listener.AcceptTcpClientAsync();
                var connection = new ClientConnection(tcpClient);
                _ = Task.Run(() => HandleClientAsync(connection));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Помилка підключення: {ex.Message}");
            }
        }
    }

    private static async Task HandleClientAsync(ClientConnection client)
    {
        try
        {
            while (client.IsConnected)
            {
                string? line = await client.ReadLineAsync();
                if (line == null)
                {
                    break;
                }

                line = line.Trim();
                if (string.IsNullOrEmpty(line))
                {
                    continue;
                }

                string[] parts = line.Split(':', 3);
                string command = parts[0].ToUpperInvariant();

                switch (command)
                {
                    case "START":
                        await HandleStartCommand(client, parts);
                        break;

                    case "MOVE":
                        await HandleMoveCommand(client, parts);
                        break;

                    case "OFFER_DRAW":
                        await HandleOfferDrawCommand(client);
                        break;

                    case "DRAW_RESPONSE":
                        await HandleDrawResponseCommand(client, parts);
                        break;

                    case "SURRENDER":
                        await HandleSurrenderCommand(client);
                        break;

                    case "QUIT":
                        client.Close();
                        return;
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Помилка обробки клієнта {client.Name}: {ex.Message}");
        }
        finally
        {
            HandleClientDisconnect(client);
        }
    }

    private static async Task HandleStartCommand(ClientConnection client, string[] parts)
    {
        if (parts.Length < 3)
        {
            return;
        }

        string modeStr = parts[1].Trim().ToUpperInvariant();
        client.Name = parts[2].Trim();

        if (modeStr == "PVE")
        {
            client.PlayerSymbol = 'X';
            var session = new GameSession(GameMode.PvE, client);
            client.Session = session;

            await client.SendAsync("GAME_START:Людина-комп'ютер:X:Комп'ютер");
            await client.SendAsync($"BOARD:{new string(session.Board)}:X:Ваш хід");
            Console.WriteLine($"Почато гру PvE для {client.Name}");
        }
        else if (modeStr == "PVP")
        {
            ClientConnection? opponent = null;

            lock (QueueLock)
            {
                while (WaitingQueue.Count > 0)
                {
                    var candidate = WaitingQueue.Dequeue();
                    if (candidate.IsConnected)
                    {
                        opponent = candidate;
                        break;
                    }
                }

                if (opponent == null)
                {
                    WaitingQueue.Enqueue(client);
                }
            }

            if (opponent == null)
            {
                await client.SendAsync("WAITING:Очікування другого гравця...");
                Console.WriteLine($"Гравець {client.Name} в черзі очікування PvP");
            }
            else
            {
                opponent.PlayerSymbol = 'X';
                client.PlayerSymbol = 'O';

                var session = new GameSession(GameMode.PvP, opponent, client);
                opponent.Session = session;
                client.Session = session;

                await opponent.SendAsync($"GAME_START:Людина-людина:X:{client.Name}");
                await client.SendAsync($"GAME_START:Людина-людина:O:{opponent.Name}");

                await opponent.SendAsync($"BOARD:{new string(session.Board)}:X:Ваш хід");
                await client.SendAsync($"BOARD:{new string(session.Board)}:X:Хід суперника ({opponent.Name})");

                Console.WriteLine($"Почато гру PvP: {opponent.Name} (X) проти {client.Name} (O)");
            }
        }
    }

    private static async Task HandleMoveCommand(ClientConnection client, string[] parts)
    {
        var session = client.Session;
        if (session == null || session.IsFinished)
        {
            return;
        }

        if (session.CurrentTurn != client.PlayerSymbol)
        {
            await client.SendAsync("ERROR:Зараз не ваш хід!");
            return;
        }

        if (parts.Length < 2 || !int.TryParse(parts[1], out int cellIndex))
        {
            return;
        }

        bool moved = session.MakeMove(cellIndex, client.PlayerSymbol);
        if (!moved)
        {
            await client.SendAsync("ERROR:Неприпустимий хід!");
            return;
        }

        if (session.Mode == GameMode.PvE)
        {
            if (session.IsFinished)
            {
                await EndPvESession(client, session);
                return;
            }

            await client.SendAsync($"BOARD:{new string(session.Board)}:O:Хід комп'ютера...");

            await Task.Delay(350);

            int aiMove = session.GetBestAiMove();
            if (aiMove >= 0)
            {
                session.MakeMove(aiMove, 'O');
            }

            if (session.IsFinished)
            {
                await EndPvESession(client, session);
            }
            else
            {
                await client.SendAsync($"BOARD:{new string(session.Board)}:X:Ваш хід");
            }
        }
        else
        {
            var opponent = client == session.PlayerX ? session.PlayerO : session.PlayerX;

            if (session.IsFinished)
            {
                await EndPvPSession(session);
            }
            else
            {
                await client.SendAsync($"BOARD:{new string(session.Board)}:{session.CurrentTurn}:Хід суперника");
                if (opponent != null)
                {
                    await opponent.SendAsync($"BOARD:{new string(session.Board)}:{session.CurrentTurn}:Ваш хід");
                }
            }
        }
    }

    private static async Task HandleOfferDrawCommand(ClientConnection client)
    {
        var session = client.Session;
        if (session == null || session.IsFinished)
        {
            return;
        }

        if (session.CurrentTurn != client.PlayerSymbol)
        {
            await client.SendAsync("ERROR:Пропонувати нічию можна лише під час власного ходу!");
            return;
        }

        if (session.Mode == GameMode.PvE)
        {
            session.AcceptDraw();
            await EndPvESession(client, session);
        }
        else
        {
            var opponent = client == session.PlayerX ? session.PlayerO : session.PlayerX;
            if (opponent != null)
            {
                await opponent.SendAsync($"DRAW_OFFER:{client.Name}");
                await client.SendAsync("INFO:Пропозицію нічиєї надіслано супернику. Очікування відповіді...");
            }
        }
    }

    private static async Task HandleDrawResponseCommand(ClientConnection client, string[] parts)
    {
        var session = client.Session;
        if (session == null || session.IsFinished)
        {
            return;
        }

        string answer = parts.Length > 1 ? parts[1].Trim().ToUpperInvariant() : "NO";
        var opponent = client == session.PlayerX ? session.PlayerO : session.PlayerX;

        if (answer == "ACCEPT" || answer == "YES")
        {
            session.AcceptDraw();
            await EndPvPSession(session);
        }
        else
        {
            if (opponent != null)
            {
                await opponent.SendAsync("DRAW_DECLINED:Суперник відхилив вашу пропозицію нічиєї.");
            }
        }
    }

    private static async Task HandleSurrenderCommand(ClientConnection client)
    {
        var session = client.Session;
        if (session == null || session.IsFinished)
        {
            return;
        }

        if (session.CurrentTurn != client.PlayerSymbol)
        {
            await client.SendAsync("ERROR:Визнати поразку можна лише під час власного ходу!");
            return;
        }

        session.Surrender(client.PlayerSymbol);

        if (session.Mode == GameMode.PvE)
        {
            await EndPvESession(client, session);
        }
        else
        {
            await EndPvPSession(session);
        }
    }

    private static async Task EndPvESession(ClientConnection client, GameSession session)
    {
        string status = session.Winner == client.PlayerSymbol ? "WIN" : (session.Winner == 'D' ? "DRAW" : "LOSE");
        await client.SendAsync($"BOARD:{new string(session.Board)}:{session.Winner}:Гра завершена");
        await client.SendAsync($"GAME_OVER:{status}:{session.ResultMessage}");

        await Task.Delay(500);
        client.Close();
    }

    private static async Task EndPvPSession(GameSession session)
    {
        var px = session.PlayerX;
        var po = session.PlayerO;

        if (px != null && px.IsConnected)
        {
            string statusX = session.Winner == 'X' ? "WIN" : (session.Winner == 'D' ? "DRAW" : "LOSE");
            await px.SendAsync($"BOARD:{new string(session.Board)}:{session.Winner}:Гра завершена");
            await px.SendAsync($"GAME_OVER:{statusX}:{session.ResultMessage}");
        }

        if (po != null && po.IsConnected)
        {
            string statusO = session.Winner == 'O' ? "WIN" : (session.Winner == 'D' ? "DRAW" : "LOSE");
            await po.SendAsync($"BOARD:{new string(session.Board)}:{session.Winner}:Гра завершена");
            await po.SendAsync($"GAME_OVER:{statusO}:{session.ResultMessage}");
        }

        await Task.Delay(500);

        px?.Close();
        po?.Close();
    }

    private static void HandleClientDisconnect(ClientConnection client)
    {
        lock (QueueLock)
        {
            if (WaitingQueue.Contains(client))
            {
                var remaining = WaitingQueue.Where(c => c != client && c.IsConnected).ToList();
                WaitingQueue.Clear();
                foreach (var c in remaining)
                {
                    WaitingQueue.Enqueue(c);
                }
            }
        }

        var session = client.Session;
        if (session != null && !session.IsFinished)
        {
            session.Surrender(client.PlayerSymbol);
            var opponent = client == session.PlayerX ? session.PlayerO : session.PlayerX;
            if (opponent != null && opponent.IsConnected)
            {
                _ = opponent.SendAsync($"GAME_OVER:WIN:Суперник від'єднався від сервера. Вам зараховано перемогу!");
                _ = Task.Delay(500).ContinueWith(_ => opponent.Close());
            }
        }

        client.Close();
    }
}
