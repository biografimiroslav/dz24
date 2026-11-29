namespace Server;

public enum GameMode
{
    PvE,
    PvP
}

public class GameSession
{
    private static readonly int[][] WinningLines = new int[][]
    {
        new[] { 0, 1, 2 },
        new[] { 3, 4, 5 },
        new[] { 6, 7, 8 },
        new[] { 0, 3, 6 },
        new[] { 1, 4, 7 },
        new[] { 2, 5, 8 },
        new[] { 0, 4, 8 },
        new[] { 2, 4, 6 }
    };

    public string Id { get; } = Guid.NewGuid().ToString();
    public GameMode Mode { get; }
    public char[] Board { get; } = new char[9];
    public char CurrentTurn { get; private set; } = 'X';
    public bool IsFinished { get; private set; }
    public string ResultMessage { get; private set; } = string.Empty;
    public char Winner { get; private set; } = ' ';
    public bool DrawOfferedByX { get; set; }
    public bool DrawOfferedByO { get; set; }

    public ClientConnection PlayerX { get; }
    public ClientConnection? PlayerO { get; set; }

    public GameSession(GameMode mode, ClientConnection playerX, ClientConnection? playerO = null)
    {
        Mode = mode;
        PlayerX = playerX;
        PlayerO = playerO;

        for (int i = 0; i < 9; i++)
        {
            Board[i] = ' ';
        }
    }

    public bool MakeMove(int index, char symbol)
    {
        if (IsFinished || index < 0 || index >= 9 || Board[index] != ' ' || CurrentTurn != symbol)
        {
            return false;
        }

        Board[index] = symbol;
        CheckGameState();

        if (!IsFinished)
        {
            CurrentTurn = CurrentTurn == 'X' ? 'O' : 'X';
        }

        return true;
    }

    public int GetBestAiMove()
    {
        for (int i = 0; i < 9; i++)
        {
            if (Board[i] == ' ')
            {
                Board[i] = 'O';
                if (CheckWin('O'))
                {
                    Board[i] = ' ';
                    return i;
                }
                Board[i] = ' ';
            }
        }

        for (int i = 0; i < 9; i++)
        {
            if (Board[i] == ' ')
            {
                Board[i] = 'X';
                if (CheckWin('X'))
                {
                    Board[i] = ' ';
                    return i;
                }
                Board[i] = ' ';
            }
        }

        if (Board[4] == ' ')
        {
            return 4;
        }

        int[] corners = { 0, 2, 6, 8 };
        foreach (int c in corners)
        {
            if (Board[c] == ' ')
            {
                return c;
            }
        }

        for (int i = 0; i < 9; i++)
        {
            if (Board[i] == ' ')
            {
                return i;
            }
        }

        return -1;
    }

    public void Surrender(char surrenderingPlayer)
    {
        if (IsFinished)
        {
            return;
        }

        IsFinished = true;
        Winner = surrenderingPlayer == 'X' ? 'O' : 'X';
        ResultMessage = $"Гравець {surrenderingPlayer} визнав поразку. Перемога {Winner}!";
    }

    public void AcceptDraw()
    {
        if (IsFinished)
        {
            return;
        }

        IsFinished = true;
        Winner = 'D';
        ResultMessage = "Гравці погодилися на нічию.";
    }

    private void CheckGameState()
    {
        if (CheckWin('X'))
        {
            IsFinished = true;
            Winner = 'X';
            ResultMessage = "Перемога гравця X!";
            return;
        }

        if (CheckWin('O'))
        {
            IsFinished = true;
            Winner = 'O';
            ResultMessage = "Перемога гравця O!";
            return;
        }

        bool hasEmpty = Board.Any(c => c == ' ');
        if (!hasEmpty)
        {
            IsFinished = true;
            Winner = 'D';
            ResultMessage = "Нічия! Вільних клітинок більше немає.";
        }
    }

    private bool CheckWin(char s)
    {
        foreach (var line in WinningLines)
        {
            if (Board[line[0]] == s && Board[line[1]] == s && Board[line[2]] == s)
            {
                return true;
            }
        }
        return false;
    }
}
