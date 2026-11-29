namespace dz;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public partial class MainWindow : Window
{
    private readonly GameClientService _clientService = new();
    private readonly Button[] _cells;
    private char _mySymbol = ' ';
    private bool _isMyTurn = false;
    private bool _gameActive = false;

    public MainWindow()
    {
        InitializeComponent();

        _cells = new Button[]
        {
            cell0, cell1, cell2,
            cell3, cell4, cell5,
            cell6, cell7, cell8
        };

        _clientService.GameStarted += OnGameStarted;
        _clientService.WaitingForOpponent += OnWaitingForOpponent;
        _clientService.BoardUpdated += OnBoardUpdated;
        _clientService.DrawOffered += OnDrawOffered;
        _clientService.DrawDeclined += OnDrawDeclined;
        _clientService.GameOver += OnGameOver;
        _clientService.ErrorReceived += OnErrorReceived;
        _clientService.Disconnected += OnDisconnected;
    }

    private async void BtnConnect_Click(object sender, RoutedEventArgs e)
    {
        string name = txtPlayerName.Text.Trim();
        string ip = txtServerIp.Text.Trim();

        if (string.IsNullOrWhiteSpace(name))
        {
            ShowConnectionError("Введіть ваше ім'я.");
            txtPlayerName.Focus();
            return;
        }

        if (string.IsNullOrWhiteSpace(ip))
        {
            ShowConnectionError("Введіть IP адресу сервера.");
            txtServerIp.Focus();
            return;
        }

        if (!int.TryParse(txtServerPort.Text.Trim(), out int port))
        {
            ShowConnectionError("Некоректний порт сервера.");
            txtServerPort.Focus();
            return;
        }

        string mode = rbPvE.IsChecked == true ? "PVE" : "PVP";

        btnConnect.IsEnabled = false;
        txtConnectionStatus.Visibility = Visibility.Collapsed;

        bool connected = await _clientService.ConnectAsync(ip, port, mode, name);
        if (!connected)
        {
            ShowConnectionError("Не вдалося підключитися до сервера. Перевірте адресу та запуск сервера.");
            btnConnect.IsEnabled = true;
        }
    }

    private void OnWaitingForOpponent(string message)
    {
        Dispatcher.Invoke(() =>
        {
            viewConnection.Visibility = Visibility.Collapsed;
            viewGame.Visibility = Visibility.Visible;
            txtModeBadge.Text = "Режим: Людина-людина";
            txtPlayerSymbolBadge.Text = "Ви: X";
            txtOpponentBadge.Text = "Суперник: Очікування...";
            txtTurnStatus.Text = message;
            pnlGameOver.Visibility = Visibility.Collapsed;
            pnlDrawOffer.Visibility = Visibility.Collapsed;
            pnlNotification.Visibility = Visibility.Collapsed;
            SetBoardEnabled(false);
            btnOfferDraw.IsEnabled = false;
            btnSurrender.IsEnabled = false;
        });
    }

    private void OnGameStarted(string mode, char symbol, string opponentName)
    {
        Dispatcher.Invoke(() =>
        {
            _mySymbol = symbol;
            _gameActive = true;
            _isMyTurn = symbol == 'X';

            viewConnection.Visibility = Visibility.Collapsed;
            viewGame.Visibility = Visibility.Visible;
            pnlGameOver.Visibility = Visibility.Collapsed;
            pnlDrawOffer.Visibility = Visibility.Collapsed;
            pnlNotification.Visibility = Visibility.Collapsed;

            txtModeBadge.Text = $"Режим: {mode}";
            txtPlayerSymbolBadge.Text = $"Ви: {_mySymbol}";
            txtOpponentBadge.Text = $"Суперник: {opponentName}";

            ResetBoardUi();
            UpdateTurnState();
        });
    }

    private void OnBoardUpdated(string board, char currentTurn, string status)
    {
        Dispatcher.Invoke(() =>
        {
            if (board.Length >= 9)
            {
                for (int i = 0; i < 9; i++)
                {
                    char c = board[i];
                    _cells[i].Content = c == ' ' ? string.Empty : c.ToString();
                    if (c == 'X')
                    {
                        _cells[i].Foreground = new SolidColorBrush(Color.FromRgb(37, 99, 235));
                    }
                    else if (c == 'O')
                    {
                        _cells[i].Foreground = new SolidColorBrush(Color.FromRgb(220, 38, 38));
                    }
                }
            }

            _isMyTurn = _gameActive && currentTurn == _mySymbol;
            txtTurnStatus.Text = status;

            UpdateTurnState();
        });
    }

    private void UpdateTurnState()
    {
        if (_isMyTurn)
        {
            cardTurnStatus.Background = new SolidColorBrush(Color.FromRgb(240, 253, 244));
            cardTurnStatus.BorderBrush = new SolidColorBrush(Color.FromRgb(34, 197, 94));
            txtTurnStatus.Foreground = new SolidColorBrush(Color.FromRgb(21, 128, 61));
            btnOfferDraw.IsEnabled = true;
            btnSurrender.IsEnabled = true;

            for (int i = 0; i < 9; i++)
            {
                _cells[i].IsEnabled = string.IsNullOrEmpty(_cells[i].Content?.ToString());
            }
        }
        else
        {
            cardTurnStatus.Background = new SolidColorBrush(Color.FromRgb(248, 250, 252));
            cardTurnStatus.BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240));
            txtTurnStatus.Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105));
            btnOfferDraw.IsEnabled = false;
            btnSurrender.IsEnabled = false;

            SetBoardEnabled(false);
        }
    }

    private async void Cell_Click(object sender, RoutedEventArgs e)
    {
        if (!_gameActive || !_isMyTurn)
        {
            return;
        }

        if (sender is Button btn && btn.Tag != null && int.TryParse(btn.Tag.ToString(), out int index))
        {
            if (string.IsNullOrEmpty(btn.Content?.ToString()))
            {
                btn.IsEnabled = false;
                _isMyTurn = false;
                btnOfferDraw.IsEnabled = false;
                btnSurrender.IsEnabled = false;
                await _clientService.SendMoveAsync(index);
            }
        }
    }

    private async void BtnOfferDraw_Click(object sender, RoutedEventArgs e)
    {
        if (!_gameActive || !_isMyTurn)
        {
            return;
        }

        await _clientService.SendOfferDrawAsync();
    }

    private void OnDrawOffered(string opponent)
    {
        Dispatcher.Invoke(() =>
        {
            txtDrawOfferPrompt.Text = $"{opponent} пропонує завершити гру внічию!";
            pnlDrawOffer.Visibility = Visibility.Visible;
        });
    }

    private async void BtnAcceptDraw_Click(object sender, RoutedEventArgs e)
    {
        pnlDrawOffer.Visibility = Visibility.Collapsed;
        await _clientService.SendDrawResponseAsync(true);
    }

    private async void BtnDeclineDraw_Click(object sender, RoutedEventArgs e)
    {
        pnlDrawOffer.Visibility = Visibility.Collapsed;
        await _clientService.SendDrawResponseAsync(false);
    }

    private void OnDrawDeclined(string message)
    {
        Dispatcher.Invoke(() =>
        {
            txtNotification.Text = message;
            pnlNotification.Visibility = Visibility.Visible;
            _ = Task.Delay(3000).ContinueWith(_ => Dispatcher.Invoke(() => pnlNotification.Visibility = Visibility.Collapsed));
        });
    }

    private async void BtnSurrender_Click(object sender, RoutedEventArgs e)
    {
        if (!_gameActive || !_isMyTurn)
        {
            return;
        }

        var result = MessageBox.Show("Ви дійсно бажаєте визнати поразку?", "Визнання поразки", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result == MessageBoxResult.Yes)
        {
            await _clientService.SendSurrenderAsync();
        }
    }

    private void OnGameOver(string result, string reason)
    {
        Dispatcher.Invoke(() =>
        {
            _gameActive = false;
            _isMyTurn = false;
            SetBoardEnabled(false);
            btnOfferDraw.IsEnabled = false;
            btnSurrender.IsEnabled = false;
            pnlDrawOffer.Visibility = Visibility.Collapsed;

            pnlGameOver.Visibility = Visibility.Visible;
            txtGameOverReason.Text = reason;

            if (result == "WIN")
            {
                txtGameOverTitle.Text = "ПЕРЕМОГА!";
                txtGameOverTitle.Foreground = new SolidColorBrush(Color.FromRgb(16, 185, 129));
            }
            else if (result == "LOSE")
            {
                txtGameOverTitle.Text = "ПОРАЗКА!";
                txtGameOverTitle.Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68));
            }
            else
            {
                txtGameOverTitle.Text = "НІЧИЯ!";
                txtGameOverTitle.Foreground = new SolidColorBrush(Color.FromRgb(245, 158, 11));
            }

            txtTurnStatus.Text = "Партія завершена";
        });
    }

    private void OnErrorReceived(string message)
    {
        Dispatcher.Invoke(() =>
        {
            txtNotification.Text = message;
            pnlNotification.Visibility = Visibility.Visible;
            _ = Task.Delay(3000).ContinueWith(_ => Dispatcher.Invoke(() => pnlNotification.Visibility = Visibility.Collapsed));
        });
    }

    private void OnDisconnected()
    {
        Dispatcher.Invoke(() =>
        {
            if (_gameActive)
            {
                _gameActive = false;
                _isMyTurn = false;
                SetBoardEnabled(false);
                btnOfferDraw.IsEnabled = false;
                btnSurrender.IsEnabled = false;
                txtNotification.Text = "З'єднання з сервером розірвано.";
                pnlNotification.Visibility = Visibility.Visible;
            }
            btnConnect.IsEnabled = true;
        });
    }

    private void BtnReturnMenu_Click(object sender, RoutedEventArgs e)
    {
        _clientService.Disconnect();
        viewGame.Visibility = Visibility.Collapsed;
        viewConnection.Visibility = Visibility.Visible;
        btnConnect.IsEnabled = true;
    }

    private void BtnExitGame_Click(object sender, RoutedEventArgs e)
    {
        _clientService.Disconnect();
        viewGame.Visibility = Visibility.Collapsed;
        viewConnection.Visibility = Visibility.Visible;
        btnConnect.IsEnabled = true;
    }

    private void ResetBoardUi()
    {
        foreach (var cell in _cells)
        {
            cell.Content = string.Empty;
            cell.IsEnabled = true;
        }
    }

    private void SetBoardEnabled(bool enabled)
    {
        foreach (var cell in _cells)
        {
            cell.IsEnabled = enabled;
        }
    }

    private void ShowConnectionError(string msg)
    {
        txtConnectionStatus.Text = msg;
        txtConnectionStatus.Visibility = Visibility.Visible;
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _clientService.Disconnect();
    }
}
