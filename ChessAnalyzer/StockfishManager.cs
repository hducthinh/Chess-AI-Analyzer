using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ChessAnalyzer
{
    /// <summary>
    /// Thông tin chi tiết của một nước đi trong danh sách TopMoves
    /// </summary>
    public class MoveInfo
    {
        public int Rank { get; set; }
        public string Move { get; set; }
        public string Evaluation { get; set; }
    }

    /// <summary>
    /// Class chứa kết quả trả về từ Stockfish
    /// </summary>
    public class EngineResult
    {
        public string BestMove { get; set; }
        public string Evaluation { get; set; }
        public List<MoveInfo> TopMoves { get; set; } = new List<MoveInfo>();
    }

    /// <summary>
    /// Lớp quản lý Stockfish Engine giao tiếp qua chuẩn UCI (Universal Chess Interface).
    /// </summary>
    public class StockfishManager : IDisposable
    {
        private Process _process;
        private StreamWriter _writer;
        private StreamReader _reader;
        private readonly string _enginePath;
        private readonly SemaphoreSlim _semaphore = new SemaphoreSlim(1, 1);
        private bool _isDisposed = false;

        /// <summary>
        /// Khởi tạo StockfishManager với đường dẫn tới file thực thi.
        /// </summary>
        /// <param name="enginePath">Đường dẫn file stockfish.exe (mặc định: "stockfish.exe")</param>
        public StockfishManager(string enginePath = "stockfish.exe")
        {
            _enginePath = enginePath;
        }

        /// <summary>
        /// Khởi tạo process chạy ngầm Stockfish và thiết lập luồng giao tiếp.
        /// </summary>
        public async Task StartAsync()
        {
            // Xử lý lỗi nếu file exe không tồn tại
            if (!File.Exists(_enginePath))
            {
                throw new FileNotFoundException($"Không tìm thấy file Stockfish engine tại: {_enginePath}. Vui lòng kiểm tra lại đường dẫn.");
            }

            _process = new Process();
            _process.StartInfo.FileName = _enginePath;
            _process.StartInfo.UseShellExecute = false;       // Bắt buộc để Redirect IO
            _process.StartInfo.RedirectStandardInput = true;  // Mở luồng gửi lệnh đến Engine
            _process.StartInfo.RedirectStandardOutput = true; // Mở luồng đọc kết quả từ Engine
            _process.StartInfo.CreateNoWindow = true;         // Chạy ngầm, không hiện cửa sổ Console

            _process.Start();

            _writer = _process.StandardInput;
            _reader = _process.StandardOutput;

            // Bắt đầu giao thức UCI
            await SendCommandAsync("uci");
            
            // Đọc kết quả cho đến khi Stockfish báo "uciok" (đã sẵn sàng giao thức UCI)
            while (true)
            {
                var line = await _reader.ReadLineAsync();
                if (line == "uciok") break;
            }
            
            // Xác nhận engine đã thực sự vào trạng thái sẵn sàng
            await SendCommandAsync("isready");
            while (true)
            {
                var line = await _reader.ReadLineAsync();
                if (line == "readyok") break;
            }
        }

        /// <summary>
        /// Gửi lệnh dạng text tới Engine.
        /// </summary>
        private async Task SendCommandAsync(string command)
        {
            if (_writer != null && _process != null && !_process.HasExited)
            {
                await _writer.WriteLineAsync(command);
                await _writer.FlushAsync();
            }
        }

        /// <summary>
        /// Gửi FEN bàn cờ và yêu cầu tính toán trong khoảng thời gian nhất định.
        /// </summary>
        /// <param name="fen">Chuỗi FEN mô tả vị trí cờ</param>
        /// <param name="searchTimeMs">Thời gian cho phép Engine suy nghĩ (theo mili-giây)</param>
        /// <param name="maxMoves">Số lượng nước đi tốt nhất muốn tìm kiếm (MultiPV), mặc định là 3</param>
        /// <returns>EngineResult chứa Nước đi tốt nhất, Điểm đánh giá (Evaluation) và danh sách Top Nước đi</returns>
        public async Task<EngineResult> SendPositionAndGetBestMoveAsync(string fen, int searchTimeMs, int maxMoves = 3)
        {
            if (_process == null || _process.HasExited)
            {
                throw new InvalidOperationException("Stockfish engine chưa được khởi tạo hoặc process đã bị đóng.");
            }

            await _semaphore.WaitAsync();
            try
            {
                // Cấu hình số lượng nước đi trả về (MultiPV)
                await SendCommandAsync($"setoption name MultiPV value {maxMoves}");

                // Thiết lập vị trí bàn cờ hiện tại dựa trên FEN
                await SendCommandAsync($"position fen {fen}");
                
                // Yêu cầu bắt đầu tính toán với thời gian searchTimeMs
                await SendCommandAsync($"go movetime {searchTimeMs}");

                string bestMove = string.Empty;
                string evaluation = string.Empty;
                var topMovesDict = new Dictionary<int, MoveInfo>();

                // Pattern bóc tách thông tin multipv, score và pv (nước đi đầu tiên trong variation)
                var infoRegex = new Regex(@"multipv\s+(\d+).*?score\s+(cp\s+-?\d+|mate\s+-?\d+).*?pv\s+([a-h][1-8][a-h][1-8][qrbn]?)");
                
                // Pattern bóc tách bestmove (vd: bestmove d1c1 hoặc bestmove e7e8q)
                var bestMoveRegex = new Regex(@"bestmove\s+([a-h][1-8][a-h][1-8][qrbn]?)");

                // Liên tục đọc luồng output từ Engine
                while (true)
                {
                    string line = await _reader.ReadLineAsync();
                    if (string.IsNullOrEmpty(line)) continue;

                    // Các dòng log quá trình phân tích sẽ bắt đầu bằng "info"
                    if (line.StartsWith("info"))
                    {
                        var match = infoRegex.Match(line);
                        if (match.Success)
                        {
                            int rank = int.Parse(match.Groups[1].Value);
                            string score = match.Groups[2].Value; // vd: cp 63
                            string move = match.Groups[3].Value;  // vd: e2e4

                            topMovesDict[rank] = new MoveInfo
                            {
                                Rank = rank,
                                Evaluation = score,
                                Move = move
                            };

                            // Cập nhật evaluation chính thức từ nước đi tốt nhất (rank 1)
                            if (rank == 1)
                            {
                                evaluation = score;
                            }
                        }
                    }
                    // Khi kết thúc tính toán, Engine sẽ trả về dòng "bestmove ..."
                    else if (line.StartsWith("bestmove"))
                    {
                        var match = bestMoveRegex.Match(line);
                        if (match.Success)
                        {
                            bestMove = match.Groups[1].Value;
                        }
                        else
                        {
                            // Xử lý các trường hợp cờ bí, hết nước đi (Engine trả về "bestmove (none)")
                            bestMove = line.Split(' ')[1];
                        }
                        break;
                    }
                }

                var topMovesList = topMovesDict.Values.ToList();
                topMovesList.Sort((a, b) => a.Rank.CompareTo(b.Rank));

                return new EngineResult
                {
                    BestMove = bestMove,
                    Evaluation = evaluation,
                    TopMoves = topMovesList
                };
            }
            finally
            {
                _semaphore.Release();
            }
        }

        /// <summary>
        /// Dọn dẹp tài nguyên (Hủy luồng, đóng Engine).
        /// </summary>
        public void Dispose()
        {
            if (!_isDisposed)
            {
                if (_process != null && !_process.HasExited)
                {
                    // Gửi lệnh quit để tắt Engine một cách an toàn
                    _writer?.WriteLine("quit");
                    _process.WaitForExit(1000); // Đợi tối đa 1s
                    
                    if (!_process.HasExited)
                    {
                        _process.Kill(); // Ép buộc đóng nếu Engine bị treo
                    }
                }

                _writer?.Dispose();
                _reader?.Dispose();
                _process?.Dispose();

                _isDisposed = true;
            }
        }
    }
}
