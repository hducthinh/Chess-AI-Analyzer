using System;
using System.Collections.Generic;
using ChessChallenge.API;

namespace ChessAnalyzer
{
    public static class TacticalAnalyzer
    {
        // ===================================================================================
        // BỔ SUNG YÊU CẦU: Ràng buộc luồng (Thread Constraints)
        // Toàn bộ logic quét Bitboard trong class này sử dụng các phép toán Bitwise cực nhanh
        // (O(1) cho các phép AND/OR/XOR và mask). Do đó, nó có thể chạy đồng bộ (Synchronous)
        // trực tiếp trên luồng UI (Main Thread) sau mỗi nước đi mà không gây nghẽn (UI Thread Blocking).
        // ===================================================================================

        /// <summary>
        /// Lấy danh sách các ô có Tốt thông (Passed Pawns) của phe chỉ định.
        /// </summary>
        public static List<Square> GetPassedPawns(Board board, bool isWhite)
        {
            List<Square> passedPawns = new List<Square>();
            ulong myPawns = board.GetPieceBitboard(PieceType.Pawn, isWhite);
            ulong enemyPawns = board.GetPieceBitboard(PieceType.Pawn, !isWhite);

            while (myPawns != 0)
            {
                int sqIndex = BitboardHelper.ClearAndGetIndexOfLSB(ref myPawns);
                Square sq = new Square(sqIndex);

                // Ý nghĩa hình học: Tạo một "Mặt nạ Tốt thông" (Passed Pawn Mask).
                // Quét 3 cột dọc (file - 1, file, file + 1) từ vị trí hàng (rank + 1 cho Trắng, rank - 1 cho Đen) 
                // tiến về cuối bàn cờ. Nếu vùng này KHÔNG chứa bất kỳ Tốt địch nào (OpponentPawns & PassedPawnMask == 0), 
                // thì quân Tốt đang xét là một Tốt Thông.
                ulong passedMask = 0;
                int rankDir = isWhite ? 1 : -1;
                
                for (int r = sq.Rank + rankDir; r >= 0 && r <= 7; r += rankDir)
                {
                    for (int f = Math.Max(0, sq.File - 1); f <= Math.Min(7, sq.File + 1); f++)
                    {
                        passedMask |= 1ul << (r * 8 + f);
                    }
                }

                if ((enemyPawns & passedMask) == 0)
                {
                    passedPawns.Add(sq);
                }
            }
            return passedPawns;
        }

        /// <summary>
        /// Lấy danh sách các ô có Tốt cô lập (Isolated Pawns).
        /// </summary>
        public static List<Square> GetIsolatedPawns(Board board, bool isWhite)
        {
            List<Square> isolatedPawns = new List<Square>();
            ulong myPawns = board.GetPieceBitboard(PieceType.Pawn, isWhite);
            ulong allMyPawns = myPawns; // Giữ lại bản sao để so sánh

            while (myPawns != 0)
            {
                int sqIndex = BitboardHelper.ClearAndGetIndexOfLSB(ref myPawns);
                Square sq = new Square(sqIndex);

                // Ý nghĩa hình học: Mặt nạ Tốt cô lập (Isolated Pawn Mask).
                // Quét toàn bộ 8 hàng trên 2 cột liền kề (trái và phải) của quân Tốt.
                // Nếu không có bất kỳ Tốt đồng minh nào nằm trên 2 cột này, nó là Tốt cô lập.
                ulong isolatedMask = 0;
                if (sq.File > 0)
                {
                    for (int r = 0; r < 8; r++) isolatedMask |= 1ul << (r * 8 + (sq.File - 1));
                }
                if (sq.File < 7)
                {
                    for (int r = 0; r < 8; r++) isolatedMask |= 1ul << (r * 8 + (sq.File + 1));
                }

                if ((allMyPawns & isolatedMask) == 0)
                {
                    isolatedPawns.Add(sq);
                }
            }
            return isolatedPawns;
        }

        /// <summary>
        /// Lấy danh sách các ô có Tốt lạc hậu (Backward Pawns).
        /// </summary>
        public static List<Square> GetBackwardPawns(Board board, bool isWhite)
        {
            List<Square> backwardPawns = new List<Square>();
            ulong myPawns = board.GetPieceBitboard(PieceType.Pawn, isWhite);
            ulong allMyPawns = myPawns;
            ulong enemyPawns = board.GetPieceBitboard(PieceType.Pawn, !isWhite);

            while (myPawns != 0)
            {
                int sqIndex = BitboardHelper.ClearAndGetIndexOfLSB(ref myPawns);
                Square sq = new Square(sqIndex);

                // Tính toán Tốt lạc hậu:
                // 1. Phải có Tốt đối phương cản trở ở cột hiện tại hoặc kiểm soát ô tiến lên.
                // 2. Tốt đồng minh ở các cột liền kề đã tiến lên phía trước (hoặc không có), 
                //    khiến Tốt hiện tại không thể được bảo vệ bởi Tốt đồng minh nếu nó tiến lên.
                int rankDir = isWhite ? 1 : -1;
                
                // Mask tìm Tốt đồng minh ở các hàng phía sau hoặc ngang hàng trên cột kề
                ulong supportMask = 0;
                int startRank = isWhite ? 0 : sq.Rank;
                int endRank = isWhite ? sq.Rank : 7;
                
                for (int r = startRank; r <= endRank; r++)
                {
                    if (sq.File > 0) supportMask |= 1ul << (r * 8 + (sq.File - 1));
                    if (sq.File < 7) supportMask |= 1ul << (r * 8 + (sq.File + 1));
                }

                // Nếu không có Tốt nào có khả năng hỗ trợ từ phía sau/ngang hàng
                if ((allMyPawns & supportMask) == 0)
                {
                    // Ô phía trước (Stop square)
                    int forwardSqIndex = (sq.Rank + rankDir) * 8 + sq.File;
                    if (forwardSqIndex >= 0 && forwardSqIndex < 64)
                    {
                        Square forwardSq = new Square(forwardSqIndex);
                        ulong stopSquareMask = 1ul << forwardSqIndex;
                        
                        // Nếu Tốt tiến lên bị đối phương kiểm soát bởi Tốt địch (Pawn Attacks)
                        ulong enemyPawnAttacks = 0;
                        ulong tempEnemyPawns = enemyPawns;
                        while(tempEnemyPawns != 0)
                        {
                            int epIdx = BitboardHelper.ClearAndGetIndexOfLSB(ref tempEnemyPawns);
                            enemyPawnAttacks |= BitboardHelper.GetPawnAttacks(new Square(epIdx), !isWhite);
                        }

                        if ((enemyPawnAttacks & stopSquareMask) != 0)
                        {
                            backwardPawns.Add(sq);
                        }
                    }
                }
            }
            return backwardPawns;
        }

        /// <summary>
        /// Lấy danh sách quân cờ bị ghim (Pinned Pieces).
        /// Hỗ trợ cả Ghim tuyệt đối (Absolute Pin - ghim vào Vua) và Ghim tương đối (Relative Pin - ghim vào Hậu).
        /// </summary>
        public static List<Square> GetPinnedPieces(Board board, bool isWhite)
        {
            List<Square> pinnedSquares = new List<Square>();
            ulong myPieces = isWhite ? board.WhitePiecesBitboard : board.BlackPiecesBitboard;
            
            // Lấy vị trí Vua (cho Ghim tuyệt đối) và Hậu (cho Ghim tương đối)
            Square kingSq = board.GetKingSquare(isWhite);
            ulong myQueens = board.GetPieceBitboard(PieceType.Queen, isWhite);
            List<Square> targetSquares = new List<Square>() { kingSq };
            
            while(myQueens != 0)
            {
                targetSquares.Add(new Square(BitboardHelper.ClearAndGetIndexOfLSB(ref myQueens)));
            }

            ulong enemyRooks = board.GetPieceBitboard(PieceType.Rook, !isWhite) | board.GetPieceBitboard(PieceType.Queen, !isWhite);
            ulong enemyBishops = board.GetPieceBitboard(PieceType.Bishop, !isWhite) | board.GetPieceBitboard(PieceType.Queen, !isWhite);

            foreach (var targetSq in targetSquares)
            {
                // Ý nghĩa hình học: Bắn tia (Raycast) từ mục tiêu quan trọng (Vua/Hậu) ra xung quanh.
                // Nếu tia chạm một quân địch có khả năng trượt (Xe/Tượng/Hậu), ta xét lại tia đó.
                // Nếu trên đường nối giữa mục tiêu và quân địch có CHÍNH XÁC 1 quân đồng minh chặn lại,
                // thì quân đồng minh đó đang bị ghim (Pinned).
                
                // Tia ngang/dọc (Rook attacks)
                ulong rookRays = BitboardHelper.GetSliderAttacks(PieceType.Rook, targetSq, board.AllPiecesBitboard);
                // Tia chéo (Bishop attacks)
                ulong bishopRays = BitboardHelper.GetSliderAttacks(PieceType.Bishop, targetSq, board.AllPiecesBitboard);

                // Lấy các quân địch chiếu gián tiếp qua 1 blocker
                ulong xRayRookAttacks = BitboardHelper.GetSliderAttacks(PieceType.Rook, targetSq, board.AllPiecesBitboard ^ rookRays);
                ulong xRayBishopAttacks = BitboardHelper.GetSliderAttacks(PieceType.Bishop, targetSq, board.AllPiecesBitboard ^ bishopRays);

                ulong pinners = (xRayRookAttacks & enemyRooks) | (xRayBishopAttacks & enemyBishops);

                while (pinners != 0)
                {
                    int pinnerIdx = BitboardHelper.ClearAndGetIndexOfLSB(ref pinners);
                    Square pinnerSq = new Square(pinnerIdx);

                    // Tìm quân cản (Blocker) nằm giữa mục tiêu và Pinner
                    ulong rayFromPinner = 0;
                    if (targetSq.Rank == pinnerSq.Rank || targetSq.File == pinnerSq.File)
                    {
                         rayFromPinner = BitboardHelper.GetSliderAttacks(PieceType.Rook, pinnerSq, board.AllPiecesBitboard);
                    }
                    else
                    {
                         rayFromPinner = BitboardHelper.GetSliderAttacks(PieceType.Bishop, pinnerSq, board.AllPiecesBitboard);
                    }

                    // Giao của tia từ mục tiêu và tia từ Pinner chính là quân cản
                    ulong blockerMask = rayFromPinner & (rookRays | bishopRays) & myPieces;
                    
                    if (blockerMask != 0)
                    {
                        pinnedSquares.Add(new Square(BitboardHelper.ClearAndGetIndexOfLSB(ref blockerMask)));
                    }
                }
            }

            return pinnedSquares;
        }

        /// <summary>
        /// Lấy danh sách quân cờ không được bảo vệ (Unprotected Pieces).
        /// </summary>
        public static List<Square> GetUnprotectedPieces(Board board, bool isWhite)
        {
            List<Square> unprotectedPieces = new List<Square>();
            ulong myPieces = isWhite ? board.WhitePiecesBitboard : board.BlackPiecesBitboard;
            ulong myPiecesCopy = myPieces;

            // Xây dựng bản đồ các ô được quân ta bảo vệ (Defended Squares)
            ulong defendedSquares = 0;
            
            // Tạm thời xóa Vua khỏi board để tính đúng các tia X-ray bảo vệ quân nằm sau Vua?
            // Thực ra chỉ cần tính tất cả các nước đi tấn công (attacks) của toàn bộ quân phe mình.
            while (myPiecesCopy != 0)
            {
                int sqIndex = BitboardHelper.ClearAndGetIndexOfLSB(ref myPiecesCopy);
                Square sq = new Square(sqIndex);
                Piece piece = board.GetPiece(sq);

                if (piece.PieceType == PieceType.Pawn)
                {
                    defendedSquares |= BitboardHelper.GetPawnAttacks(sq, isWhite);
                }
                else if (piece.PieceType == PieceType.Knight)
                {
                    defendedSquares |= BitboardHelper.GetKnightAttacks(sq);
                }
                else if (piece.PieceType == PieceType.King)
                {
                    defendedSquares |= BitboardHelper.GetKingAttacks(sq);
                }
                else if (piece.PieceType == PieceType.Bishop || piece.PieceType == PieceType.Rook || piece.PieceType == PieceType.Queen)
                {
                    // Đối với quân trượt (Slider), khi chúng bảo vệ một quân đồng minh, 
                    // quân đồng minh đó đóng vai trò là vật cản (blocker).
                    // Do đó GetSliderAttacks truyền vào AllPiecesBitboard là đủ để thấy nó "chạm" tới quân đồng minh.
                    if (piece.PieceType == PieceType.Bishop || piece.PieceType == PieceType.Queen)
                        defendedSquares |= BitboardHelper.GetSliderAttacks(PieceType.Bishop, sq, board.AllPiecesBitboard);
                    if (piece.PieceType == PieceType.Rook || piece.PieceType == PieceType.Queen)
                        defendedSquares |= BitboardHelper.GetSliderAttacks(PieceType.Rook, sq, board.AllPiecesBitboard);
                }
            }

            // Quét lại toàn bộ quân ta, nếu quân nào KHÔNG nằm trong defendedSquares thì là không được bảo vệ
            ulong unprotectedMask = myPieces & ~defendedSquares;
            while (unprotectedMask != 0)
            {
                int sqIndex = BitboardHelper.ClearAndGetIndexOfLSB(ref unprotectedMask);
                unprotectedPieces.Add(new Square(sqIndex));
            }

            return unprotectedPieces;
        }
    }
}
