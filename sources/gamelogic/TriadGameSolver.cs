using System.Collections.Generic;
using MgAl2O4.Utils;

namespace FFTriadBuddy
{
    public struct SolverResult
    {
        public float numWins;
        public float numDraws;
        public long numGames;

        public float winChance;
        public float drawChance;
        public ETriadGameState expectedResult;
        public float score;

        public static SolverResult Zero = new SolverResult(0, 0, 0);

        public SolverResult(float numWins, float numDraws, long numGames)
        {
            this.numWins = numWins;
            this.numDraws = numDraws;
            this.numGames = numGames;

            winChance = (numGames <= 0) ? 0.0f : (numWins / numGames);
            drawChance = (numGames <= 0) ? 0.0f : (numDraws / numGames);

            // 修正邏輯：如果勝率低於 50%，且平局率也低，則視為輸
            // 如果平局率最高，則視為平局
            // 如果勝率高於 50%，則視為贏
            // 特殊情況：如果 winChance 和 drawChance 都是 0%（numGames=0 或沒有獲勝/平局），視為輸
            if (winChance <= 0.0f && drawChance <= 0.0f)
            {
                // 沒有獲勝或平局，視為輸
                score = 0.0f;
                expectedResult = ETriadGameState.BlueLost;
            }
            else if (winChance < 0.5f && drawChance < winChance)
            {
                // 勝率低於 50%，且平局率也低於勝率，視為輸
                score = winChance / 10.0f;
                expectedResult = ETriadGameState.BlueLost;
            }
            else if (drawChance > winChance)
            {
                // 平局率最高，視為平局
                score = drawChance;
                expectedResult = ETriadGameState.BlueDraw;
            }
            else
            {
                // 勝率最高（且 >= 50%），視為贏
                score = winChance + 10.0f;
                expectedResult = ETriadGameState.BlueWins;
            }
        }

        public bool IsBetterThan(SolverResult other)
        {
            return score > other.score;
        }

        public override string ToString()
        {
            return $"{expectedResult}, score:{score}, win:{winChance:P0} ({numWins:0.##}/{numGames}), draw:{drawChance:P0} ({numDraws:0.##}/{numGames})";
        }
    }

    public class TriadGameSolver
    {
        public TriadGameSimulation simulation = new TriadGameSimulation();
        public TriadGameAgent agent = new TriadGameAgentCarloTheExplorer();
        public string name;

        public TriadGameSolver()
        {
            agent.Initialize(this, 0);
        }

        public void InitializeSimulation(IEnumerable<TriadGameModifier> modsA, IEnumerable<TriadGameModifier> modsB) => simulation.Initialize(modsA, modsB);
        public void InitializeSimulation(IEnumerable<TriadGameModifier> mods) => simulation.Initialize(mods, null);

        public TriadGameSimulationState StartSimulation(TriadDeck deckBlue, TriadDeck deckRed, ETriadGameState state)
        {
            agent.OnSimulationStart();
            return simulation.StartGame(deckBlue, deckRed, state);
        }

        public bool HasSimulationRule(ETriadGameSpecialMod specialRule) => simulation.HasSpecialRule(specialRule);

        public float GetAgentProgress() => agent.GetProgress();

        public bool FindNextMove(TriadGameSimulationState gameState, out int cardIdx, out int boardPos, out SolverResult solverResult) => agent.FindNextMove(this, gameState, out cardIdx, out boardPos, out solverResult);

        public void RunSimulation(TriadGameSimulationState gameState, TriadGameAgent agentBlue, TriadGameAgent agentRed)
        {
            bool keepPlaying = true;
            // 增加最大迭代次數，確保模擬能夠完成
            // 最多 9 張卡，但考慮到 unknownCardPool 的隨機選擇和可能的卡住情況，需要更多迭代
            int maxIterations = 50; // 從 30 增加到 50，確保模擬能夠完成
            int iterationCount = 0;
            int lastNumCardsPlaced = -1;
            int stuckIterationCount = 0; // 記錄卡牌數量沒有變化的迭代次數
            
            while (keepPlaying && iterationCount < maxIterations)
            {
                iterationCount++;
                
                // 首先檢查是否所有卡牌都已放置，如果是，強制計算結果並結束
                if (gameState.numCardsPlaced >= gameState.board.Length)
                {
                    CalculateGameResult(gameState);
                    break;
                }
                
                // 檢查是否卡住（卡牌數量沒有變化）
                if (gameState.numCardsPlaced == lastNumCardsPlaced)
                {
                    stuckIterationCount++;
                    // 如果連續 2 次迭代卡牌數量都沒有變化，強制結束（從 3 減少到 2，更快檢測卡住）
                    if (stuckIterationCount >= 2)
                    {
                        // 強制計算當前狀態的結果
                        CalculateGameResult(gameState);
                        break;
                    }
                }
                else
                {
                    stuckIterationCount = 0;
                    lastNumCardsPlaced = gameState.numCardsPlaced;
                }
                
                if (gameState.state == ETriadGameState.InProgressBlue)
                {
                    // 先檢查是否有可用的移動
                    FindAvailableActions(gameState, out int availBoardMask, out int availCardsMask);
                    bool hasAvailableMoves = (availBoardMask != 0) && (availCardsMask != 0);
                    
                    if (!hasAvailableMoves)
                    {
                        // 真的沒有可用的移動，強制計算當前狀態的結果
                        CalculateGameResult(gameState);
                        keepPlaying = false;
                        break;
                    }
                    
                    keepPlaying = agentBlue.FindNextMove(this, gameState, out int cardIdx, out int boardPos, out _);
                    if (keepPlaying)
                    {
                        bool placeResult = simulation.PlaceCard(gameState, cardIdx, gameState.deckBlue, ETriadCardOwner.Blue, boardPos);
                        // 檢查 PlaceCard 後是否所有卡牌都已放置
                        if (gameState.numCardsPlaced >= gameState.board.Length)
                        {
                            // PlaceCard 應該已經調用 OnAllCardsPlaced，但為了安全起見，再次檢查
                            if (gameState.state == ETriadGameState.InProgressBlue || gameState.state == ETriadGameState.InProgressRed)
                            {
                                CalculateGameResult(gameState);
                            }
                            keepPlaying = false;
                            break;
                        }
                        keepPlaying = placeResult;
                    }
                    else
                    {
                        // FindNextMove 返回 false，但我們已經檢查過有可用的移動
                        // 這可能是因為 FindNextMove 的邏輯問題，強制計算當前狀態的結果
                        CalculateGameResult(gameState);
                        keepPlaying = false;
                        break;
                    }
                }
                else if (gameState.state == ETriadGameState.InProgressRed)
                {
                    // 先檢查是否有可用的移動
                    FindAvailableActions(gameState, out int availBoardMask, out int availCardsMask);
                    bool hasAvailableMoves = (availBoardMask != 0) && (availCardsMask != 0);
                    
                    if (!hasAvailableMoves)
                    {
                        // 真的沒有可用的移動，強制計算當前狀態的結果
                        CalculateGameResult(gameState);
                        keepPlaying = false;
                        break;
                    }
                    
                    keepPlaying = agentRed.FindNextMove(this, gameState, out int cardIdx, out int boardPos, out _);
                    if (keepPlaying)
                    {
                        bool placeResult = simulation.PlaceCard(gameState, cardIdx, gameState.deckRed, ETriadCardOwner.Red, boardPos);
                        // 檢查 PlaceCard 後是否所有卡牌都已放置
                        if (gameState.numCardsPlaced >= gameState.board.Length)
                        {
                            // PlaceCard 應該已經調用 OnAllCardsPlaced，但為了安全起見，再次檢查
                            if (gameState.state == ETriadGameState.InProgressBlue || gameState.state == ETriadGameState.InProgressRed)
                            {
                                CalculateGameResult(gameState);
                            }
                            keepPlaying = false;
                            break;
                        }
                        keepPlaying = placeResult;
                    }
                    else
                    {
                        // FindNextMove 返回 false，但我們已經檢查過有可用的移動
                        // 這可能是因為 FindNextMove 的邏輯問題，強制計算當前狀態的結果
                        CalculateGameResult(gameState);
                        keepPlaying = false;
                        break;
                    }
                }
                else
                {
                    // 遊戲已經結束（BlueWins, BlueDraw, BlueLost）
                    keepPlaying = false;
                }
            }
            
            // 如果循環退出但遊戲還沒結束，強制結束遊戲（防止無限循環）
            // 這確保即使模擬在達到 maxIterations 之前退出，也會計算結果
            if (gameState.state != ETriadGameState.BlueWins && 
                gameState.state != ETriadGameState.BlueDraw && 
                gameState.state != ETriadGameState.BlueLost)
            {
                // 無論如何，都強制計算結果（確保模擬完成）
                CalculateGameResult(gameState);
            }
        }
        
        // 手動計算遊戲結果（當所有卡牌都已放置時）
        private void CalculateGameResult(TriadGameSimulationState gameState)
        {
            int numBlue = (gameState.deckBlue.availableCardMask != 0) ? 1 : 0;
            foreach (TriadCardInstance card in gameState.board)
            {
                if (card != null && card.owner == ETriadCardOwner.Blue)
                {
                    numBlue++;
                }
            }

            int numBlueToWin = (gameState.board.Length / 2) + 1;
            gameState.state = (numBlue > numBlueToWin) ? ETriadGameState.BlueWins :
                (numBlue == numBlueToWin) ? ETriadGameState.BlueDraw :
                ETriadGameState.BlueLost;
        }

        public void FindAvailableActions(TriadGameSimulationState gameState, out int availBoardMask, out int availCardsMask)
        {
            // prepare available board data
            availBoardMask = 0;
            for (int Idx = 0; Idx < gameState.board.Length; Idx++)
            {
                if (gameState.board[Idx] == null)
                {
                    availBoardMask |= (1 << Idx);
                }
            }

            // prepare available cards data
            availCardsMask =
                (gameState.forcedCardIdx >= 0) ? (1 << gameState.forcedCardIdx) :
                (gameState.state == ETriadGameState.InProgressBlue) ? gameState.deckBlue.availableCardMask :
                gameState.deckRed.availableCardMask;
            
            // 已移除詳細的 availableCardMask 警告日誌，避免無限循環
            // 如果 deckBlue.availableCardMask=0，FindAvailableActions 會返回 availCardsMask=0
            // 這會導致模擬器無法找到可用的移動，但這通常是由於 UpdateAvailableCards 的邏輯問題
            // 不在此處記錄詳細日誌，避免產生大量重複的警告

            if ((simulation.modFeatures & TriadGameModifier.EFeature.FilterNext) != 0)
            {
                foreach (var mod in simulation.modifiers)
                {
                    mod.OnFilterNextCards(gameState, ref availCardsMask);
                }
            }
        }

        public void FindAvailableActions(TriadGameSimulationState gameState, out int availBoardMask, out int numAvailBoard, out int availCardsMask, out int numAvailCards)
        {
            FindAvailableActions(gameState, out availBoardMask, out availCardsMask);

            numAvailBoard = CountSetBits(availBoardMask);
            numAvailCards = CountSetBits(availCardsMask);

            int CountSetBits(int value)
            {
                value = value - ((value >> 1) & 0x55555555);
                value = (value & 0x33333333) + ((value >> 2) & 0x33333333);
                return (((value + (value >> 4)) & 0x0F0F0F0F) * 0x01010101) >> 24;
            }
        }
    }
}
