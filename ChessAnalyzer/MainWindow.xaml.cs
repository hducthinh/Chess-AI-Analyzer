using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using System.Windows.Shapes;
using ChessChallenge.API;

namespace ChessAnalyzer;

public partial class MainWindow : Window
{
    private Board _board;
    private StockfishManager _stockfish;
    private ChessCoachEngine _coachEngine = new ChessCoachEngine();
    
    // Biến lưu trạng thái click để đi quân (Square nullable)
    private Square? _selectedSquare = null;
    private Button? _selectedButton = null;
    private Brush? _originalBackground = null;
    private string _lastTopMoveStr = "";

    public MainWindow()
    {
        InitializeComponent();
        _board = Board.CreateBoardFromFEN("rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1"); // Khởi tạo bàn cờ với trạng thái bắt đầu chuẩn
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        CreateChessBoardUI();
        UpdateBoardVisuals();

        // Khởi chạy Stockfish
        _stockfish = new StockfishManager(@"stockfish\stockfish-windows-x86-64-avx2.exe");
        await _stockfish.StartAsync();
        AnalyzeCurrentPosition(); // Phân tích thế cờ ban đầu
    }

    private void Window_Closed(object sender, EventArgs e)
    {
        _stockfish?.Dispose();
    }

    // Logic Sinh Bàn Cờ
    private void CreateChessBoardUI()
    {
        ChessBoardGrid.Children.Clear();

        // Duyệt từ rank 7 xuống 0 (trên xuống dưới), file 0 đến 7 (trái qua phải)
        for (int rank = 7; rank >= 0; rank--)
        {
            for (int file = 0; file <= 7; file++)
            {
                Square square = new Square(file, rank);
                Button btn = new Button
                {
                    Tag = square,
                    FontSize = 32,
                    FontWeight = FontWeights.Bold,
                    BorderThickness = new Thickness(0), // Loại bỏ viền mặc định
                    Cursor = System.Windows.Input.Cursors.Hand,
                    Padding = new Thickness(0),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    VerticalContentAlignment = VerticalAlignment.Stretch
                };

                // Màu nền giống chess.com
                bool isLightSquare = (rank + file) % 2 != 0;
                btn.Background = isLightSquare ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eeeed2")) 
                                               : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#769656"));
                btn.Foreground = isLightSquare ? Brushes.Black : Brushes.White;

                // Đăng ký sự kiện Click chuột đi quân
                btn.Click += BoardButton_Click;

                ChessBoardGrid.Children.Add(btn);
            }
        }
    }

    // Logic Click Chuột Đi Quân (Two-click mechanism)
    private void BoardButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button clickedButton) return;
        if (clickedButton.Tag is not Square clickedSquare) return;

        // Click 1: Chọn quân cờ
        if (_selectedSquare == null)
        {
            Piece piece = _board.GetPiece(clickedSquare);
            
            // Chỉ được phép chọn quân cờ có trên bàn và phải đúng lượt của phe đó
            if (!piece.IsNull && piece.IsWhite == _board.IsWhiteToMove)
            {
                _selectedSquare = clickedSquare;
                _selectedButton = clickedButton;
                _originalBackground = clickedButton.Background;

                // Highlight nền nút để báo hiệu đang chọn
                clickedButton.Background = Brushes.Yellow; 
            }
        }
        // Click 2: Chọn ô đích
        else
        {
            // Trả lại màu nền cũ cho ô đã chọn
            if (_selectedButton != null)
            {
                _selectedButton.Background = _originalBackground;
            }

            // Kiểm tra hợp lệ bằng cách lấy danh sách GetLegalMoves
            Move[] legalMoves = _board.GetLegalMoves();
            bool isValidMove = false;
            Move moveToMake = Move.NullMove;

            foreach (var legalMove in legalMoves)
            {
                // Kiểm tra xem nước đi có khớp với ô nguồn và ô đích không
                // Trùng StartSquare và TargetSquare là khớp (bao gồm cả các nước phong cấp)
                if (legalMove.StartSquare.Index == _selectedSquare.Value.Index && legalMove.TargetSquare.Index == clickedSquare.Index)
                {
                    isValidMove = true;
                    // Mặc định lấy nước cờ đầu tiên khớp (nếu là phong cấp, sẽ tự động lấy phong cấp Hậu vì nó đứng đầu danh sách)
                    moveToMake = legalMove;
                    break;
                }
            }

            if (isValidMove)
            {
                _board.MakeMove(moveToMake);
                UpdateBoardVisuals();
                AnalyzeCurrentPosition(); // Cập nhật Giao diện & Kết nối Engine
            }

            // Reset trạng thái sau khi đã click lần 2 (dù hợp lệ hay không)
            _selectedSquare = null;
            _selectedButton = null;
            _originalBackground = null;
        }
    }

    // Cập nhật Giao diện hiển thị quân cờ
    private void UpdateBoardVisuals()
    {
        foreach (UIElement element in ChessBoardGrid.Children)
        {
            if (element is Button btn && btn.Tag is Square square)
            {
                Grid contentGrid = new Grid();
                
                Piece piece = _board.GetPiece(square);
                if (!piece.IsNull)
                {
                    string colorStr = piece.IsWhite ? "w" : "b";
                    string typeStr = piece.PieceType switch {
                        PieceType.Pawn => "p",
                        PieceType.Knight => "n",
                        PieceType.Bishop => "b",
                        PieceType.Rook => "r",
                        PieceType.Queen => "q",
                        PieceType.King => "k",
                        _ => ""
                    };
                    
                    string path = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Pieces", $"{colorStr}{typeStr}.png");
                    if (System.IO.File.Exists(path))
                    {
                        Image img = new Image 
                        { 
                            Source = new BitmapImage(new Uri(path, UriKind.Absolute)),
                            Margin = new Thickness(0)
                        };
                        contentGrid.Children.Add(img);
                    }
                    else
                    {
                        // Fallback
                        contentGrid.Children.Add(new TextBlock { Text = typeStr.ToUpper(), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center });
                    }
                }

                // Thêm tọa độ (Tên cột, tên hàng)
                bool isLightSquare = (square.Rank + square.File) % 2 != 0;
                Brush textBrush = isLightSquare ? new SolidColorBrush((Color)ColorConverter.ConvertFromString("#769656"))
                                                : new SolidColorBrush((Color)ColorConverter.ConvertFromString("#eeeed2"));

                if (square.File == 0) // Cột A: Hiển thị Rank (1-8)
                {
                    contentGrid.Children.Add(new TextBlock {
                        Text = (square.Rank + 1).ToString(),
                        FontWeight = FontWeights.Bold,
                        FontSize = 11,
                        Margin = new Thickness(3, 3, 0, 0),
                        VerticalAlignment = VerticalAlignment.Top,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        Foreground = textBrush
                    });
                }
                
                if (square.Rank == 0) // Hàng 1: Hiển thị File (a-h)
                {
                    contentGrid.Children.Add(new TextBlock {
                        Text = ((char)('a' + square.File)).ToString(),
                        FontWeight = FontWeights.Bold,
                        FontSize = 11,
                        Margin = new Thickness(0, 0, 3, 3),
                        VerticalAlignment = VerticalAlignment.Bottom,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Foreground = textBrush
                    });
                }

                btn.Content = contentGrid;
            }
        }
    }

    // Kết nối Engine lấy đánh giá
    private async void AnalyzeCurrentPosition()
    {
        if (_stockfish == null) return;

        TxtCoachAdvice.Text = "Đang phân tích nước đi...";

        string fen = _board.GetFenString();
        
        // Gọi Stockfish (cho phép nghĩ 1 giây rưỡi, tìm 3 nước đi tốt nhất)
        var result = await _stockfish.SendPositionAndGetBestMoveAsync(fen, searchTimeMs: 1500, maxMoves: 3);

        UpdateEvalBar(result.Evaluation);

        _lastTopMoveStr = result.BestMove;
        UpdateOverlays();

        StringBuilder advice = new StringBuilder();
        foreach (var move in result.TopMoves)
        {
            // Lấy giải thích từ Coach Engine
            string explanation = _coachEngine.GetMoveExplanation(_board, move.Move);
            
            advice.AppendLine($"► Top {move.Rank}: {move.Move} ({move.Evaluation}) - {explanation}");
            advice.AppendLine(); // Dòng trống cho dễ đọc
        }
        
        TxtCoachAdvice.Text = advice.ToString();

        // Tự động đi quân Đen
        if (!_board.IsWhiteToMove && result.TopMoves.Count > 0)
        {
            string bestMoveStr = result.BestMove;
            if (!string.IsNullOrEmpty(bestMoveStr) && bestMoveStr != "(none)")
            {
                await Task.Delay(500);

                Move botMove = new Move(bestMoveStr, _board);
                
                // Hiển thị ý đồ của Đen (sử dụng _coachEngine)
                string blackIntent = _coachEngine.GetMoveExplanation(_board, bestMoveStr);
                TxtBlackIntent.Text = $"Nước đi: {bestMoveStr}\nÝ đồ: {blackIntent}";

                _board.MakeMove(botMove);
                UpdateBoardVisuals();

                // Đảm bảo xóa highlight (nếu có lỗi logic giao diện trước đó)
                if (_selectedButton != null && _originalBackground != null)
                {
                    _selectedButton.Background = _originalBackground;
                    _selectedSquare = null;
                    _selectedButton = null;
                    _originalBackground = null;
                }

                // Phân tích lại cho lượt của Trắng
                AnalyzeCurrentPosition();
            }
        }
    }

    private void UpdateEvalBar(string evaluationStr)
    {
        // evaluationStr thường có dạng "cp 45" hoặc "mate 2"
        double whitePercentage = 50.0; // Mặc định cân bằng
        double evalNumber = 0;

        if (evaluationStr.StartsWith("cp "))
        {
            if (int.TryParse(evaluationStr.Replace("cp ", ""), out int cpValue))
            {
                // Stockfish trả về cp theo góc nhìn của phe ĐANG TỚI LƯỢT ĐI
                if (!_board.IsWhiteToMove) cpValue = -cpValue; // Đảo lại theo góc nhìn Trắng
                
                evalNumber = cpValue / 100.0;
                
                // Công thức ánh xạ centipawn sang phần trăm (giới hạn 5% - 95%)
                whitePercentage = Math.Clamp(50 + (cpValue / 15.0), 5, 95);
            }
        }
        else if (evaluationStr.StartsWith("mate "))
        {
            if (int.TryParse(evaluationStr.Replace("mate ", ""), out int mateValue))
            {
                if (!_board.IsWhiteToMove) mateValue = -mateValue;
                
                if (mateValue > 0) {
                    whitePercentage = 100.0;
                    TxtEvalNumber.Text = $"M{mateValue}";
                    WhiteEvalBar.Height = 480;
                    return;
                } else {
                    whitePercentage = 0.0;
                    TxtEvalNumber.Text = $"M{-mateValue}";
                    WhiteEvalBar.Height = 0;
                    return;
                }
            }
        }

        // Cập nhật giao diện thanh Eval
        double totalHeight = 480.0;
        WhiteEvalBar.Height = (whitePercentage / 100.0) * totalHeight;
        
        // Hiển thị số float (vd: +0.4 hoặc -1.2)
        if (evalNumber > 0)
        {
            TxtEvalNumber.Text = $"+{evalNumber:F1}";
            TxtEvalNumber.VerticalAlignment = VerticalAlignment.Bottom;
            TxtEvalNumber.Foreground = Brushes.Black;
        }
        else if (evalNumber < 0)
        {
            TxtEvalNumber.Text = $"{evalNumber:F1}";
            TxtEvalNumber.VerticalAlignment = VerticalAlignment.Top;
            TxtEvalNumber.Foreground = Brushes.White;
        }
        else
        {
            TxtEvalNumber.Text = "0.0";
            TxtEvalNumber.VerticalAlignment = VerticalAlignment.Center;
            TxtEvalNumber.Foreground = Brushes.Gray;
        }
    }

    private void VisualSetting_Click(object sender, RoutedEventArgs e)
    {
        UpdateOverlays();
    }

    private void UpdateOverlays()
    {
        // Lệnh OverlayCanvas.Children.Clear():
        // Bắt buộc phải clear toàn bộ các đối tượng hình học cũ (Line, Rectangle) 
        // trước khi vẽ frame mới để tránh hiện tượng chồng chất các mũi tên của nước đi cũ.
        if (OverlayCanvas == null) return;
        OverlayCanvas.Children.Clear();

        double cellWidth = 480.0 / 8;
        double cellHeight = 480.0 / 8;

        // Hàm tiện ích: Lấy tâm của ô cờ
        // Ý nghĩa: Tọa độ WPF (0,0) ở góc trên bên trái, trong khi Rank 0 của Chess-Challenge là hàng dưới cùng.
        // X = (File * CellWidth) + (CellWidth / 2)
        // Y = ((7 - Rank) * CellHeight) + (CellHeight / 2)
        Point GetSquareCenter(Square sq)
        {
            return new Point((sq.File * cellWidth) + (cellWidth / 2), ((7 - sq.Rank) * cellHeight) + (cellHeight / 2));
        }

        void DrawHighlight(Square sq, Brush brush, double thickness)
        {
            Rectangle rect = new Rectangle
            {
                Width = cellWidth - thickness,
                Height = cellHeight - thickness,
                Stroke = brush,
                StrokeThickness = thickness,
                Fill = new SolidColorBrush(Color.FromArgb(50, ((SolidColorBrush)brush).Color.R, ((SolidColorBrush)brush).Color.G, ((SolidColorBrush)brush).Color.B))
            };
            Canvas.SetLeft(rect, sq.File * cellWidth + thickness / 2);
            Canvas.SetTop(rect, (7 - sq.Rank) * cellHeight + thickness / 2);
            OverlayCanvas.Children.Add(rect);
        }

        // Tô sáng Quân bị ghim (Pinned)
        if (ChkPinned.IsChecked == true)
        {
            var pinnedSquares = TacticalAnalyzer.GetPinnedPieces(_board, _board.IsWhiteToMove);
            foreach (var sq in pinnedSquares) DrawHighlight(sq, Brushes.Red, 3);
        }

        // Tô sáng Quân không được bảo vệ (Unprotected)
        if (ChkUnprotected.IsChecked == true)
        {
            var unprotectedSquares = TacticalAnalyzer.GetUnprotectedPieces(_board, _board.IsWhiteToMove);
            foreach (var sq in unprotectedSquares) DrawHighlight(sq, Brushes.Orange, 3);
        }

        // Tô sáng Tốt thông (Passed)
        if (ChkPassedPawn.IsChecked == true)
        {
            var passedSquares = TacticalAnalyzer.GetPassedPawns(_board, _board.IsWhiteToMove);
            foreach (var sq in passedSquares) DrawHighlight(sq, Brushes.LimeGreen, 3);
        }

        // Tô sáng Tốt cô lập (Isolated)
        if (ChkIsolatedPawn.IsChecked == true)
        {
            var isolatedSquares = TacticalAnalyzer.GetIsolatedPawns(_board, _board.IsWhiteToMove);
            foreach (var sq in isolatedSquares) DrawHighlight(sq, Brushes.Gold, 3);
        }

        // Tô sáng Tốt lạc hậu (Backward)
        if (ChkBackwardPawn.IsChecked == true)
        {
            var backwardSquares = TacticalAnalyzer.GetBackwardPawns(_board, _board.IsWhiteToMove);
            foreach (var sq in backwardSquares) DrawHighlight(sq, Brushes.DarkRed, 3);
        }

        // Vẽ Mũi tên đe dọa (Stockfish Top 1)
        if (ChkThreatArrow.IsChecked == true && !string.IsNullOrEmpty(_lastTopMoveStr) && _lastTopMoveStr != "(none)")
        {
            try 
            {
                Move topMove = new Move(_lastTopMoveStr, _board);
                Point p1 = GetSquareCenter(topMove.StartSquare);
                Point p2 = GetSquareCenter(topMove.TargetSquare);

                DrawArrow(p1, p2, Brushes.OrangeRed, 6);
            }
            catch {}
        }
    }

    private void DrawArrow(Point start, Point end, Brush brush, double thickness)
    {
        // Line
        Line line = new Line
        {
            X1 = start.X,
            Y1 = start.Y,
            X2 = end.X,
            Y2 = end.Y,
            Stroke = brush,
            StrokeThickness = thickness,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeStartLineCap = PenLineCap.Round,
            Opacity = 0.6
        };
        OverlayCanvas.Children.Add(line);

        // Arrow head (Polygon)
        Vector direction = new Vector(end.X - start.X, end.Y - start.Y);
        direction.Normalize();
        Vector normal = new Vector(-direction.Y, direction.X);

        double arrowLength = 20;
        double arrowWidth = 14;

        Point arrowP1 = end + direction * 5; // Dịch đầu mũi tên nhọn ra thêm chút
        Point arrowP2 = end - direction * arrowLength + normal * arrowWidth;
        Point arrowP3 = end - direction * arrowLength - normal * arrowWidth;

        Polygon arrowHead = new Polygon
        {
            Points = new PointCollection { arrowP1, arrowP2, arrowP3 },
            Fill = brush,
            Opacity = 0.6,
            Stroke = brush,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeThickness = 2
        };
        OverlayCanvas.Children.Add(arrowHead);
    }
}