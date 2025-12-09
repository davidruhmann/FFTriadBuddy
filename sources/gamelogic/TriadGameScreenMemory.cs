using System;
using System.Collections.Generic;
using System.Linq;
using MgAl2O4.Utils;

namespace FFTriadBuddy
{
    public class TriadGameScreenMemory
    {
        [Flags]
        public enum EUpdateFlags
        {
            None = 0,
            Modifiers = 1,
            Board = 2,
            RedDeck = 4,
            BlueDeck = 8,
            SwapWarning = 16,
            SwapHints = 32,
        }

        public TriadGameSimulationState gameState;
        public TriadGameSolver gameSolver;
        public TriadDeckInstanceScreen deckBlue;
        public TriadDeckInstanceScreen deckRed;
        private List<TriadCard[]> blueDeckHistory;
        private TriadCard[] playerDeckPattern;
        private TriadNpc lastScanNpc;
        private bool lastIsPlayerRed;
        private bool bHasSwapRule;
        private bool bHasRestartRule;
        private bool bHasOpenRule;
        public int swappedBlueCardIdx;
        public bool logScan;

        public TriadGameScreenMemory()
        {
            gameSolver = new TriadGameSolver();
            gameState = new TriadGameSimulationState();
            deckBlue = new TriadDeckInstanceScreen();
            deckRed = new TriadDeckInstanceScreen();
            blueDeckHistory = new List<TriadCard[]>();
            bHasSwapRule = false;
            swappedBlueCardIdx = -1;
            lastScanNpc = null;
            lastIsPlayerRed = false;
            logScan = true;
        }

        /// <summary>
        /// 確保牌組已正確初始化（特別是 unknownCardPool），在第一次調用 FindNextMove 之前使用
        /// </summary>
        public void EnsureDecksInitialized(TriadNpc selectedNpc, bool isPlayerRed, int numCardsPlaced = 0)
        {
            if (selectedNpc == null)
            {
                return;
            }

            // 對於"玩家" NPC，使用更大的 unknownCardPool（但受位掩碼限制）
            // 考慮到 numVisibleCards = 5，maxBits = 31 - 5 = 26，所以 unknownCardPool 最多可以是 26 張
            // 但為了確保模擬能夠完成，我們使用 20 張（平衡準確性和性能）
            const int maxUnknownPoolSizeForPlayer = 20; // 對於"玩家" NPC，使用 20 張卡牌
            const int maxUnknownPoolSizeForOthers = 10; // 對於其他情況，使用 10 張卡牌

            // 如果 NPC 是"玩家"（ID 130），確保紅方的 unknownCardPool 已填充
            if (selectedNpc.Id == 130)
            {
                // 確保 deckRed.deck 不為 null
                if (deckRed.deck == null)
                {
                    deckRed.deck = new TriadDeck();
                }
                
                // 如果 unknownCardPool 為空或小於 maxUnknownPoolSizeForPlayer，填充所有可能的卡牌（但只使用前 maxUnknownPoolSizeForPlayer 張）
                // 因為對方（玩家）的卡牌其實是所有卡，完全不知道，只能通過卡牌上來模擬最佳步
                if (deckRed.deck.unknownCardPool.Count == 0 || deckRed.deck.unknownCardPool.Count < maxUnknownPoolSizeForPlayer)
                {
                    var allCards = new List<TriadCard>();
                    var cardDB = TriadCardDB.Get();
                    if (cardDB != null && cardDB.cards != null)
                    {
                        for (int idx = 0; idx < cardDB.cards.Count; idx++)
                        {
                            var card = cardDB.cards[idx];
                            if (card != null && card.IsValid())
                            {
                                allCards.Add(card);
                            }
                        }
                        // 按 OptimizerScore 排序，取前 maxUnknownPoolSizeForPlayer 張數值最好的卡牌
                        // 這樣可以確保模擬時使用最有代表性的卡牌
                        allCards = allCards.OrderByDescending(c => c.OptimizerScore).Take(maxUnknownPoolSizeForPlayer).ToList();
                    }
                    
                    deckRed.deck.unknownCardPool = allCards;
                    deckRed.deck.UpdateDeckId();
                }
                
                // 初始化 availableCardMask（包含可見卡牌和 unknownCardPool）
                // 先計算可見卡牌的位掩碼
                int visibleCardsMask = 0;
                if (deckRed.cards != null)
                {
                    int hiddenCardId = TriadCardDB.Get().hiddenCard.Id;
                    for (int idx = 0; idx < deckRed.cards.Length && idx < 5; idx++)
                    {
                        if (deckRed.cards[idx] != null && deckRed.cards[idx].Id != hiddenCardId)
                        {
                            visibleCardsMask |= (1 << idx);
                        }
                    }
                }
                
                // 然後添加 unknownCardPool 的位（即使 visibleCardsMask 為 0，也要設置 unknownPoolMask）
                int numVisibleCards = 5;
                int firstUnknownPoolIdx = numVisibleCards + deckRed.deck.knownCards.Count;
                
                // 確保 firstUnknownPoolIdx 不會導致溢出
                if (firstUnknownPoolIdx >= 31)
                {
                    // 如果 firstUnknownPoolIdx 太大，只使用可見卡牌
                    deckRed.availableCardMask = visibleCardsMask;
                    if (logScan && visibleCardsMask == 0)
                    {
                        Logger.WriteLine("EnsureDecksInitialized: 警告 - 紅方 firstUnknownPoolIdx={0} >= 31，無法設置 unknownPool，availableCardMask=0x{1:X8}", 
                            firstUnknownPoolIdx, deckRed.availableCardMask);
                    }
                }
                else
                {
                    // 對於"玩家" NPC，使用更大的 unknownCardPool（最多 20 張）
                    // 但根據已放置的卡牌數量和可見卡牌數量，動態減少 unknownCardPool 的位數
                    // 如果已經有可見卡牌或已放置的卡牌，應該減少 unknownCardPool 的位數，避免模擬無法完成
                    int maxUnknownPoolBits;
                    bool hasVisibleCards = (visibleCardsMask != 0);
                    if ((numCardsPlaced >= 1 || hasVisibleCards) && deckRed.deck.unknownCardPool.Count > 0)
                    {
                        // 計算剩餘需要放置的卡牌數量（假設 board 大小為 9）
                        int remainingCards = 9 - numCardsPlaced;
                        // 計算紅方還需要放置的卡牌數量（假設是輪流放置）
                        // 如果 numCardsPlaced 是奇數，說明紅方剛下完，下次輪到藍方，所以紅方還需要 (remainingCards + 1) / 2 張
                        // 如果 numCardsPlaced 是偶數，說明藍方剛下完，下次輪到紅方，所以紅方還需要 remainingCards / 2 張
                        int redCardsRemaining = (numCardsPlaced % 2 == 0) ? (remainingCards + 1) / 2 : remainingCards / 2;
                        
                        // 如果有可見卡牌，進一步減少 unknownCardPool 的位數
                        // 因為可見卡牌已經確定了，不需要那麼多 unknownCardPool
                        int visibleCardsCount = 0;
                        for (int idx = 0; idx < 5; idx++)
                        {
                            if ((visibleCardsMask & (1 << idx)) != 0)
                            {
                                visibleCardsCount++;
                            }
                        }
                        
                        // 限制 unknownCardPool 的位數：
                        // 1. 當 numCardsPlaced <= 3 時，使用非常嚴格的限制（最多 3 張）
                        // 2. 當 numCardsPlaced > 3 時，根據剩餘卡牌數量計算
                        // 3. 如果有可見卡牌，進一步減少
                        int minUnknownPoolBits = 3;
                        int maxUnknownPoolBitsLimit;
                        
                        if (numCardsPlaced <= 3)
                        {
                            // 早期階段，使用非常嚴格的限制（最多 3 張，確保模擬能夠完成）
                            maxUnknownPoolBitsLimit = 3;
                        }
                        else
                        {
                            // 後期階段，根據剩餘卡牌數量計算
                            int safetyMargin = hasVisibleCards ? 1 : 2;
                            maxUnknownPoolBitsLimit = Math.Max(minUnknownPoolBits, redCardsRemaining + safetyMargin);
                        }
                        
                        maxUnknownPoolBits = Math.Min(maxUnknownPoolBitsLimit, Math.Min(deckRed.deck.unknownCardPool.Count, Math.Min(maxUnknownPoolSizeForPlayer, 31 - firstUnknownPoolIdx)));
                    }
                    else
                    {
                        // 第一張牌（numCardsPlaced == 0 且沒有可見卡牌）時，使用完整的 unknownCardPool
                        maxUnknownPoolBits = Math.Min(deckRed.deck.unknownCardPool.Count, Math.Min(maxUnknownPoolSizeForPlayer, 31 - firstUnknownPoolIdx));
                    }
                    
                    if (maxUnknownPoolBits > 0)
                    {
                        int unknownPoolMask = ((1 << maxUnknownPoolBits) - 1) << firstUnknownPoolIdx;
                        deckRed.availableCardMask = visibleCardsMask | unknownPoolMask;
                        // 只在 verbose 模式下記錄，避免 log 過多
                        if (logScan)
                        {
                            Logger.WriteLine("EnsureDecksInitialized: 設置紅方 availableCardMask=0x{0:X8} ({1}) (visible: 0x{2:X8}, unknownPool: 0x{3:X8}, firstIdx: {4}, maxBits: {5}, totalPool: {6}, numCardsPlaced: {7})", 
                                deckRed.availableCardMask, deckRed.availableCardMask, visibleCardsMask, unknownPoolMask, firstUnknownPoolIdx, maxUnknownPoolBits, deckRed.deck.unknownCardPool.Count, numCardsPlaced);
                        }
                    }
                    else
                    {
                        deckRed.availableCardMask = visibleCardsMask;
                        if (logScan && visibleCardsMask == 0)
                        {
                            Logger.WriteLine("EnsureDecksInitialized: 警告 - 紅方 availableCardMask=0x{0:X8} (visible: 0x{1:X8}, unknownCardPool.Count={2}, firstIdx={3}, maxBits={4}, numCardsPlaced={5})", 
                                deckRed.availableCardMask, visibleCardsMask, deckRed.deck.unknownCardPool.Count, firstUnknownPoolIdx, maxUnknownPoolBits, numCardsPlaced);
                        }
                    }
                }
            }

            // 檢查是否有明牌規則（All Open）
            bool bHasOpenRule = gameSolver?.simulation?.modifiers?.Any(m => m is TriadGameModifierAllOpen) ?? false;

            // 如果藍方手牌部分不可見，確保藍方的 unknownCardPool 已填充
            if (!bHasOpenRule)
            {
                // 檢查藍方手牌是否部分不可見（通過檢查 availableCardMask 是否只包含少量位）
                // 如果 availableCardMask 很小（例如 < 31，即不是所有5張卡牌都可用），可能需要填充 unknownCardPool
                bool needsBlueUnknownPool = false;
                
                if (deckBlue.deck == null || (deckBlue.deck.knownCards.Count == 0 && deckBlue.deck.unknownCardPool.Count == 0))
                {
                    // 如果藍方牌組還沒有初始化，且選擇的是藍方，則需要填充 unknownCardPool
                    // 因為在第一次調用時，可能還沒有掃描到藍方手牌
                    if (!isPlayerRed)
                    {
                        needsBlueUnknownPool = true;
                    }
                }
                else if (deckBlue.deck != null && deckBlue.deck.unknownCardPool.Count == 0)
                {
                    // 如果藍方牌組已初始化，但 unknownCardPool 為空，且 availableCardMask 很小，則需要填充
                    // 這表示藍方手牌部分不可見
                    int visibleCardsCount = 0;
                    for (int idx = 0; idx < 5; idx++)
                    {
                        if ((deckBlue.availableCardMask & (1 << idx)) != 0)
                        {
                            visibleCardsCount++;
                        }
                    }
                    if (visibleCardsCount < 5)
                    {
                        needsBlueUnknownPool = true;
                    }
                }

                if (needsBlueUnknownPool)
                {
                    var allCards = new List<TriadCard>();
                    var cardDB = TriadCardDB.Get();
                    if (cardDB != null && cardDB.cards != null)
                    {
                        for (int idx = 0; idx < cardDB.cards.Count; idx++)
                        {
                            var card = cardDB.cards[idx];
                            if (card != null && card.IsValid())
                            {
                                allCards.Add(card);
                            }
                        }
                        allCards = allCards.OrderByDescending(c => c.OptimizerScore).Take(maxUnknownPoolSizeForOthers).ToList();
                    }
                    
                    if (deckBlue.deck == null)
                    {
                        deckBlue.deck = new TriadDeck();
                    }
                    deckBlue.deck.unknownCardPool = allCards;
                    deckBlue.deck.UpdateDeckId();
                    // 已移除詳細的 EnsureDecksInitialized 填充日誌以減少 log 文件大小
                    
                    // 更新 availableCardMask（添加 unknownCardPool 的位）
                    // 但首先清除已經在牌桌上的卡牌
                    int numVisibleCards = 5;
                    int firstUnknownPoolIdx = numVisibleCards + deckBlue.deck.knownCards.Count;
                    int maxUnknownPoolBits = Math.Min(deckBlue.deck.unknownCardPool.Count, Math.Min(10, 31 - firstUnknownPoolIdx));
                    if (maxUnknownPoolBits > 0)
                    {
                        int unknownPoolMask = ((1 << maxUnknownPoolBits) - 1) << firstUnknownPoolIdx;
                        int visibleCardsMask = deckBlue.availableCardMask & 0x1F; // 只包含可見卡牌（0-4 位）
                        
                        // 清除已經在牌桌上的卡牌（藍方擁有）
                        if (this.gameState != null && this.gameState.board != null)
                        {
                            for (int idx = 0; idx < deckBlue.cards.Length; idx++)
                            {
                                if (deckBlue.cards[idx] != null && (visibleCardsMask & (1 << idx)) != 0)
                                {
                                    // 檢查這張卡牌是否在牌桌上（藍方擁有）
                                    for (int boardIdx = 0; boardIdx < this.gameState.board.Length; boardIdx++)
                                    {
                                        if (this.gameState.board[boardIdx] != null &&
                                            this.gameState.board[boardIdx].owner == ETriadCardOwner.Blue &&
                                            this.gameState.board[boardIdx].card == deckBlue.cards[idx])
                                        {
                                            visibleCardsMask &= ~(1 << idx); // 清除這張卡牌的位
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                        
                        deckBlue.availableCardMask = visibleCardsMask | unknownPoolMask;
                        Logger.WriteLine("EnsureDecksInitialized: 設置藍方 availableCardMask=0x{0:X8} ({1})", deckBlue.availableCardMask, deckBlue.availableCardMask);
                    }
                }
            }
        }

        public EUpdateFlags OnNewScan(ScannerTriad.GameState screenGame, TriadNpc selectedNpc, bool isPlayerRed = false, List<ScannerTriad.CardState> cardStates = null)
        {
            // 定義常量：對於非"玩家" NPC，使用較小的 unknownCardPool
            const int maxUnknownPoolSizeForOthers = 10; // 對於其他情況，使用 10 張卡牌
            
            EUpdateFlags updateFlags = EUpdateFlags.None;
            if (screenGame == null)
            {
                return updateFlags;
            }

            // check if game from screenshot can be continuation of cached one
            // is current state a continuation of last one?
            // ideally each blue turn is a capture until game resets = any card disappears from board
            // guess work for adding sense of persistence to screen decks
            bool bContinuesPrevState = (deckRed.deck == selectedNpc.Deck) && (lastScanNpc == selectedNpc);
            
            // 檢查牌桌是否為空（新局開始）
            bool bIsNewGame = true;
            for (int Idx = 0; Idx < screenGame.board.Length; Idx++)
            {
                if (screenGame.board[Idx] != null)
                {
                    bIsNewGame = false;
                    break;
                }
            }
            
            // 如果是新局，強制重置狀態
            if (bIsNewGame)
            {
                bContinuesPrevState = false;
                if (logScan) { Logger.WriteLine("Can't continue previous state: new game started (board is empty)"); }
            }
            else if (bContinuesPrevState)
            {
                for (int Idx = 0; Idx < gameState.board.Length; Idx++)
                {
                    bool bWasNull = gameState.board[Idx] == null;
                    bool bIsNull = screenGame.board[Idx] == null;

                    if (!bWasNull && bIsNull)
                    {
                        bContinuesPrevState = false;
                        if (logScan) { Logger.WriteLine("Can't continue previous state: board[" + Idx + "] disappeared "); }
                    }
                }
            }
            else
            {
                if (logScan) { Logger.WriteLine("Can't continue previous state: npc changed"); }
            }

            bool bModsChanged = (gameSolver.simulation.modifiers.Count != screenGame.mods.Count) || !gameSolver.simulation.modifiers.All(screenGame.mods.Contains);
            if (bModsChanged)
            {
                bHasSwapRule = false;
                bHasRestartRule = false;
                bHasOpenRule = false;
                gameSolver.simulation.modifiers.Clear();
                gameSolver.simulation.modifiers.AddRange(screenGame.mods);
                gameSolver.simulation.specialRules = ETriadGameSpecialMod.None;
                gameSolver.simulation.modFeatures = TriadGameModifier.EFeature.None;
                foreach (TriadGameModifier mod in gameSolver.simulation.modifiers)
                {
                    gameSolver.simulation.modFeatures |= mod.GetFeatures();

                    // swap rule is bad for screenshot based analysis, no good way of telling what is out of place
                    if (mod is TriadGameModifierSwap)
                    {
                        bHasSwapRule = true;
                    }
                    else if (mod is TriadGameModifierSuddenDeath)
                    {
                        bHasRestartRule = true;
                    }
                    else if (mod is TriadGameModifierAllOpen)
                    {
                        bHasOpenRule = true;
                    }
                }

                updateFlags |= EUpdateFlags.Modifiers;
                bContinuesPrevState = false;
                if (logScan) { Logger.WriteLine("Can't continue previous state: modifiers changed"); }

                deckRed.SetSwappedCard(null, -1);
            }

            // wipe blue deck history when playing with new npc (or region modifiers have changed)
            bool bRemoveBlueHistory = bModsChanged || (lastScanNpc != selectedNpc);
            if (bRemoveBlueHistory)
            {
                blueDeckHistory.Clear();
                if (bHasSwapRule && logScan) { Logger.WriteLine("Blue deck history cleared"); }
            }

            bool bRedDeckChanged = (lastScanNpc != selectedNpc) || !IsDeckMatching(deckRed, screenGame.redDeck) || (deckRed.deck != selectedNpc.Deck);
            
            // 如果 NPC 是"玩家"（ID 130）且 unknownCardPool 為空，填充數值好的卡牌
            // 注意：限制 unknownCardPool 的大小以避免位掩碼溢出（int 只有 32 位）
            // 最多只需要 20 張卡牌（5 張手牌 + 5 張已知卡牌 + 10 張未知卡牌，足夠覆蓋所有可能情況）
            // 這個檢查需要在 bRedDeckChanged 之前進行，以確保即使牌組沒有變化，unknownCardPool 也會被填充
            const int maxUnknownPoolSizeForPlayer = 20; // 對於"玩家" NPC，使用 20 張卡牌
            // 修正：即使 deckRed.deck 為 null，也應該檢查是否需要填充（在設置 deckRed.deck 之後）
            bool bNeedFillUnknownPool = (selectedNpc != null && selectedNpc.Id == 130);
            
            if (bRedDeckChanged)
            {
                updateFlags |= EUpdateFlags.RedDeck;
                deckRed.deck = selectedNpc.Deck;
                
                // 在設置 deckRed.deck 之後，檢查是否需要填充 unknownCardPool
                if (bNeedFillUnknownPool && 
                    (deckRed.deck.knownCards.Count == 0 && (deckRed.deck.unknownCardPool.Count == 0 || deckRed.deck.unknownCardPool.Count < maxUnknownPoolSizeForPlayer)))
                {
                    var allCards = new List<TriadCard>();
                    var cardDB = TriadCardDB.Get();
                    if (cardDB != null && cardDB.cards != null)
                    {
                        for (int idx = 0; idx < cardDB.cards.Count; idx++)
                        {
                            var card = cardDB.cards[idx];
                            if (card != null && card.IsValid())
                            {
                                allCards.Add(card);
                            }
                        }
                        // 按 OptimizerScore 排序，取前 maxUnknownPoolSizeForPlayer 張數值最好的卡牌
                        // 因為對方（玩家）的卡牌其實是所有卡，完全不知道，只能通過卡牌上來模擬最佳步
                        allCards = allCards.OrderByDescending(c => c.OptimizerScore).Take(maxUnknownPoolSizeForPlayer).ToList();
                    }
                    deckRed.deck.unknownCardPool = allCards;
                    deckRed.deck.UpdateDeckId();
                    // 已移除詳細的填充 unknownCardPool 日誌以減少 log 文件大小（只在首次填充時記錄一次）
                }
                
                lastScanNpc = selectedNpc;

                // needs to happen before any changed to board (gameState)
                // 先計算 gameState.numCardsPlaced，以便傳遞給 UpdateAvailableRedCards
                int numCardsPlacedOnBoard = 0;
                for (int Idx = 0; Idx < gameState.board.Length; Idx++)
                {
                    if (gameState.board[Idx] != null)
                    {
                        numCardsPlacedOnBoard++;
                    }
                }
                UpdateAvailableRedCards(deckRed, screenGame.redDeck, screenGame.blueDeck,
                    screenGame.board, deckBlue.cards, gameState.board, bContinuesPrevState, numCardsPlacedOnBoard);
            }
            else if (bNeedFillUnknownPool && deckRed.deck != null && 
                     (deckRed.deck.knownCards.Count == 0 && deckRed.deck.unknownCardPool.Count == 0))
            {
                // 即使牌組沒有變化，如果 unknownCardPool 為空，也需要填充
                // 這確保了在第一次掃描時，unknownCardPool 會被正確填充
                var allCards = new List<TriadCard>();
                var cardDB = TriadCardDB.Get();
                if (cardDB != null && cardDB.cards != null)
                {
                    for (int idx = 0; idx < cardDB.cards.Count; idx++)
                    {
                        var card = cardDB.cards[idx];
                        if (card != null && card.IsValid())
                        {
                            allCards.Add(card);
                        }
                    }
                    // 按 OptimizerScore 排序，取前 maxUnknownPoolSizeForPlayer 張數值最好的卡牌
                    allCards = allCards.OrderByDescending(c => c.OptimizerScore).Take(maxUnknownPoolSizeForPlayer).ToList();
                }
                deckRed.deck.unknownCardPool = allCards;
                deckRed.deck.UpdateDeckId();
                // 已移除詳細的填充 unknownCardPool 日誌以減少 log 文件大小
                
                // 需要更新可用卡牌，因為 unknownCardPool 已經改變
                updateFlags |= EUpdateFlags.RedDeck;
                // 先計算 gameState.numCardsPlaced，以便傳遞給 UpdateAvailableRedCards
                int numCardsPlacedOnBoard2 = 0;
                for (int Idx = 0; Idx < gameState.board.Length; Idx++)
                {
                    if (gameState.board[Idx] != null)
                    {
                        numCardsPlacedOnBoard2++;
                    }
                }
                UpdateAvailableRedCards(deckRed, screenGame.redDeck, screenGame.blueDeck,
                    screenGame.board, deckBlue.cards, gameState.board, bContinuesPrevState, numCardsPlacedOnBoard2);
            }

            // 檢查藍方牌組的變化
            // 如果藍方手牌是背面（Hidden 或 Locked），跳過更新（不明牌）
            bool bBlueDeckChanged = false;
            
            // 如果切換了玩家，強制更新藍方牌組（重新辨識）
            bool bPlayerSwitched = (lastIsPlayerRed != isPlayerRed);
            if (bPlayerSwitched)
            {
                if (logScan) { Logger.WriteLine("Player switched: {0} -> {1}, forcing blue deck update", lastIsPlayerRed ? "Red" : "Blue", isPlayerRed ? "Red" : "Blue"); }
            }
            
            // 當選擇紅方時，如果藍方手牌是背面（對手是"玩家"），為藍方創建 TriadDeck 並填充 unknownCardPool
            // 當選擇藍方時，如果藍方手牌部分可見（部分 null），也為藍方創建 TriadDeck 並填充 unknownCardPool
            // 注意：如果有明牌規則（All Open），就不需要 unknownCardPool
            if (!bHasOpenRule)
            {
                // 檢查藍方手牌是否部分或全部不可見
                bool hasHiddenBlueCards = false;
                int numVisibleBlueCards = 0;
                if (cardStates != null)
                {
                    for (int idx = 0; idx < cardStates.Count; idx++)
                    {
                        var cardState = cardStates[idx];
                        if (cardState.location == ScannerTriad.ECardLocation.BlueDeck)
                        {
                            if (cardState.state == ScannerTriad.ECardState.Visible)
                            {
                                numVisibleBlueCards++;
                            }
                            else if (cardState.state == ScannerTriad.ECardState.Hidden || cardState.state == ScannerTriad.ECardState.Locked)
                            {
                                hasHiddenBlueCards = true;
                            }
                        }
                    }
                }
                else
                {
                    // 如果沒有 cardStates，檢查 screenGame.blueDeck 中有多少 null
                    for (int idx = 0; idx < screenGame.blueDeck.Length; idx++)
                    {
                        if (screenGame.blueDeck[idx] == null)
                        {
                            hasHiddenBlueCards = true;
                        }
                        else
                        {
                            numVisibleBlueCards++;
                        }
                    }
                }
                
                // 如果有不可見的藍方手牌（部分或全部），為藍方創建 TriadDeck 並填充 unknownCardPool
                // 注意：如果選擇藍方，即使只有部分卡牌不可見，也應該填充 unknownCardPool（因為模擬需要知道可能的卡牌）
                if (hasHiddenBlueCards && (isPlayerRed || (!isPlayerRed && numVisibleBlueCards < 5)))
                {
                    if (deckBlue.deck == null || (deckBlue.deck.knownCards.Count == 0 && deckBlue.deck.unknownCardPool.Count == 0))
                    {
                        // 使用 maxUnknownPoolSizeForOthers（藍方對手使用較小的池）
                        var allCards = new List<TriadCard>();
                        var cardDB = TriadCardDB.Get();
                        if (cardDB != null && cardDB.cards != null)
                        {
                            for (int idx = 0; idx < cardDB.cards.Count; idx++)
                            {
                                var card = cardDB.cards[idx];
                                if (card != null && card.IsValid())
                                {
                                    allCards.Add(card);
                                }
                            }
                            // 按 OptimizerScore 排序，取前 maxUnknownPoolSizeForOthers 張數值最好的卡牌
                            allCards = allCards.OrderByDescending(c => c.OptimizerScore).Take(maxUnknownPoolSizeForOthers).ToList();
                        }
                        
                        if (deckBlue.deck == null)
                        {
                            deckBlue.deck = new TriadDeck();
                        }
                        deckBlue.deck.unknownCardPool = allCards;
                        deckBlue.deck.UpdateDeckId();
                 
                        
                        // 需要更新可用卡牌，因為 unknownCardPool 已經改變
                        bBlueDeckChanged = true;
                    }
                }
            }
            
            if (cardStates != null)
            {
                // 檢查藍方手牌的狀態，如果有任何一張是可見的，才進行更新
                bool hasVisibleBlueCard = false;
                int numBlueCardsInStates = 0;
                for (int idx = 0; idx < cardStates.Count; idx++)
                {
                    var cardState = cardStates[idx];
                    if (cardState.location == ScannerTriad.ECardLocation.BlueDeck)
                    {
                        numBlueCardsInStates++;
                        if (cardState.state == ScannerTriad.ECardState.Visible)
                        {
                            hasVisibleBlueCard = true;
                        }
                    }
                }
                
                // 已移除詳細的 Blue deck check 日誌以減少 log 文件大小
                // 只在有問題時記錄（見下面的 WARNING 日誌）
                
                // 如果有可見的藍方手牌，檢查是否有變化，或者如果切換了玩家，強制更新
                if (hasVisibleBlueCard)
                {
                    bool isMatching = IsDeckMatching(deckBlue, screenGame.blueDeck);
                    // 如果選擇藍方且 availableCardMask 是 0，即使 cards 匹配，也強制更新（可能是之前的更新有問題）
                    bool needsForceUpdate = (!isPlayerRed && deckBlue.availableCardMask == 0);
                    bBlueDeckChanged = bPlayerSwitched || !isMatching || needsForceUpdate;
                    // 已移除詳細的 Blue deck matching check 日誌以減少 log 文件大小
            if (bBlueDeckChanged)
            {
                updateFlags |= EUpdateFlags.BlueDeck;
                        int availableCardMaskBefore = deckBlue.availableCardMask;
                        
                        // 在更新之前，記錄哪些卡牌在牌桌上（藍方擁有）
                        int cardsOnBoardMask = 0;
                        if (gameState != null && gameState.board != null)
                        {
                            for (int idx = 0; idx < deckBlue.cards.Length; idx++)
                            {
                                if (deckBlue.cards[idx] != null)
                                {
                                    // 檢查牌桌上是否有這張卡牌（藍方擁有）
                                    for (int boardIdx = 0; boardIdx < gameState.board.Length; boardIdx++)
                                    {
                                        if (gameState.board[boardIdx] != null &&
                                            gameState.board[boardIdx].owner == ETriadCardOwner.Blue &&
                                            gameState.board[boardIdx].card == deckBlue.cards[idx])
                                        {
                                            cardsOnBoardMask |= (1 << idx);
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                        
                        deckBlue.UpdateAvailableCards(screenGame.blueDeck, gameState != null ? gameState.board : null, ETriadCardOwner.Blue);
                        
                        // 記錄 UpdateAvailableCards 之後的結果（調試用）
                        int visibleCardsMaskAfterUpdate = deckBlue.availableCardMask & 0x1F; // 只包含可見卡牌（0-4 位）
                        
                        // 調試：檢查哪些卡牌在牌桌上但仍在 availableCardMask 中
                        // 注意：這個檢查必須在 UpdateAvailableCards 之後進行，因為 UpdateAvailableCards 可能沒有正確清除在牌桌上的卡牌
                        if (gameState != null && gameState.board != null)
                        {
                            for (int idx = 0; idx < deckBlue.cards.Length; idx++)
                            {
                                if (deckBlue.cards[idx] != null && (visibleCardsMaskAfterUpdate & (1 << idx)) != 0)
                                {
                                    // 檢查這張卡牌是否在牌桌上（藍方擁有）
                                    for (int boardIdx = 0; boardIdx < gameState.board.Length; boardIdx++)
                                    {
                                        if (gameState.board[boardIdx] != null &&
                                            gameState.board[boardIdx].owner == ETriadCardOwner.Blue &&
                                            gameState.board[boardIdx].card == deckBlue.cards[idx])
                                        {
                                            if (logScan)
                                            {
                                                Logger.WriteLine("  WARNING: Blue card[{0}] ({1}) is on board at position[{2}] but still in availableCardMask! Clearing it.",
                                                    idx, deckBlue.cards[idx].Name.GetCodeName(), boardIdx);
                                            }
                                            visibleCardsMaskAfterUpdate &= ~(1 << idx);
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                        
                        // 如果藍方有 unknownCardPool（無論是紅方還是藍方），添加 unknownCardPool 的位到 availableCardMask
                        if (deckBlue.deck != null && deckBlue.deck.unknownCardPool.Count > 0)
                        {
                            int numVisibleCards = deckBlue.cards.Length; // 通常是 5
                            int firstUnknownPoolIdx = numVisibleCards + deckBlue.deck.knownCards.Count;
                            int maxUnknownPoolBits = Math.Min(deckBlue.deck.unknownCardPool.Count, Math.Min(10, 31 - firstUnknownPoolIdx));
                            
                            if (maxUnknownPoolBits > 0)
                            {
                                int unknownPoolMask = ((1 << maxUnknownPoolBits) - 1) << firstUnknownPoolIdx;
                                // 使用 UpdateAvailableCards 的結果，而不是重新計算 visibleCardsMask
                                // 這樣可以保留 UpdateAvailableCards 已經清除的在牌桌上的卡牌
                                // visibleCardsMaskAfterUpdate 已經在調試代碼中清除了在牌桌上的卡牌
                                int visibleCardsMask = visibleCardsMaskAfterUpdate; // 使用 UpdateAvailableCards 的結果（可能已修正）
                                
                                // 再次確保清除在牌桌上的卡牌（雙重檢查）
                                if (gameState != null && gameState.board != null)
                                {
                                    for (int idx = 0; idx < deckBlue.cards.Length; idx++)
                                    {
                                        if (deckBlue.cards[idx] != null && (visibleCardsMask & (1 << idx)) != 0)
                                        {
                                            // 檢查這張卡牌是否在牌桌上（藍方擁有）
                                            for (int boardIdx = 0; boardIdx < gameState.board.Length; boardIdx++)
                                            {
                                                if (gameState.board[boardIdx] != null &&
                                                    gameState.board[boardIdx].owner == ETriadCardOwner.Blue &&
                                                    gameState.board[boardIdx].card == deckBlue.cards[idx])
                                                {
                                                    visibleCardsMask &= ~(1 << idx); // 清除這張卡牌的位
                                                    if (logScan)
                                                    {
                                                        Logger.WriteLine("  INFO: Blue card[{0}] ({1}) is on board at position[{2}], clearing from availableCardMask.",
                                                            idx, deckBlue.cards[idx].Name.GetCodeName(), boardIdx);
                                                    }
                                                    break;
                                                }
                                            }
                                        }
                                    }
                                }
                                
                                deckBlue.availableCardMask = visibleCardsMask | unknownPoolMask;
                                
                                // 設置 unknownPoolMask
                                deckBlue.unknownPoolMask = ((1 << deckBlue.deck.unknownCardPool.Count) - 1) << firstUnknownPoolIdx;
                                
                                // 已移除詳細的 Blue deck 日誌以減少 log 文件大小
                            }
                        }
                        
                        // 如果 availableCardMask 減少了，但牌桌上沒有對應的卡牌，可能是暫時沒有識別到
                        // 恢復之前的 availableCardMask 中對應的位（但保留真正已放置的卡牌）
                        if (!isPlayerRed && availableCardMaskBefore > 0 && deckBlue.availableCardMask < availableCardMaskBefore)
                        {
                            int lostMask = availableCardMaskBefore & ~deckBlue.availableCardMask;
                            int shouldKeepMask = lostMask & ~cardsOnBoardMask; // 不在牌桌上的卡牌應該保留
                            if (shouldKeepMask > 0)
                            {
                                deckBlue.availableCardMask |= shouldKeepMask;
                                if (logScan)
                                {
                                    Logger.WriteLine("Blue deck: restored availableCardMask bits {0} (cards not on board but were null in scan)", shouldKeepMask);
                                }
                            }
                        }
                        
                        if (logScan)
                        {
                            // 已移除詳細的 Blue deck UpdateAvailableCards 日誌以減少 log 文件大小
                            // 只在有問題時記錄（見下面的 WARNING 日誌）
                            if (deckBlue.availableCardMask == 0)
                            {
                                Logger.WriteLine("WARNING: Blue deck availableCardMask is 0 after UpdateAvailableCards! blueDeck: [{0}], [{1}], [{2}], [{3}], [{4}]",
                                    screenGame.blueDeck[0] != null ? screenGame.blueDeck[0].Name.GetCodeName() : "null",
                                    screenGame.blueDeck[1] != null ? screenGame.blueDeck[1].Name.GetCodeName() : "null",
                                    screenGame.blueDeck[2] != null ? screenGame.blueDeck[2].Name.GetCodeName() : "null",
                                    screenGame.blueDeck[3] != null ? screenGame.blueDeck[3].Name.GetCodeName() : "null",
                                    screenGame.blueDeck[4] != null ? screenGame.blueDeck[4].Name.GetCodeName() : "null");
                            }
                        }
                    }
                }
                else
                {
                    // 如果沒有可見的藍方手牌（全部是背面）
                    if (deckBlue.deck != null && deckBlue.deck.unknownCardPool.Count > 0)
                    {
                        // 如果藍方手牌都是背面，更新 availableCardMask 來包含 unknownCardPool
                        int numVisibleCards = deckBlue.cards.Length; // 通常是 5
                        int firstUnknownPoolIdx = numVisibleCards + deckBlue.deck.knownCards.Count;
                        int maxUnknownPoolBits = Math.Min(deckBlue.deck.unknownCardPool.Count, Math.Min(10, 31 - firstUnknownPoolIdx));
                        
                        if (maxUnknownPoolBits > 0)
                        {
                            int unknownPoolMask = ((1 << maxUnknownPoolBits) - 1) << firstUnknownPoolIdx;
                            int visibleCardsMask = 0; // 沒有可見卡牌
                            deckBlue.availableCardMask = visibleCardsMask | unknownPoolMask;
                            
                            // 設置 unknownPoolMask
                            deckBlue.unknownPoolMask = ((1 << deckBlue.deck.unknownCardPool.Count) - 1) << firstUnknownPoolIdx;
                            
                            // 已移除詳細的 Blue deck (all hidden) 日誌以減少 log 文件大小
                            
                            bBlueDeckChanged = true;
                            updateFlags |= EUpdateFlags.BlueDeck;
                        }
                    }
                    else if (!isPlayerRed && logScan)
                    {
                        // 如果沒有可見的藍方手牌（全部是背面），但選擇的是藍方，且沒有 unknownCardPool，記錄警告
                        Logger.WriteLine("WARNING: No visible blue cards detected but isPlayerRed=false and no unknownCardPool! numBlueCardsInStates={0}, availableCardMask={1}", numBlueCardsInStates, deckBlue.availableCardMask);
                    }
                    // 如果沒有可見的藍方手牌（全部是背面），跳過更新，保持之前的藍方牌組數據
                }
            }
            else
            {
                // 如果沒有提供 cardStates，使用原來的邏輯（向後兼容）
                // 但需要檢查藍方手牌是否都是 null（背面），如果是則跳過更新
                bool allBlueCardsNull = true;
                int numVisibleBlueCards = 0;
                for (int idx = 0; idx < screenGame.blueDeck.Length; idx++)
                {
                    if (screenGame.blueDeck[idx] != null)
                    {
                        allBlueCardsNull = false;
                        numVisibleBlueCards++;
                    }
                }
                
                // 如果藍方手牌部分可見（部分 null），且沒有 unknownCardPool，為藍方填充 unknownCardPool
                if (!allBlueCardsNull && numVisibleBlueCards < 5 && !bHasOpenRule)
                {
                    if (deckBlue.deck == null || (deckBlue.deck.knownCards.Count == 0 && deckBlue.deck.unknownCardPool.Count == 0))
                    {
                        // 使用 maxUnknownPoolSizeForOthers（藍方對手使用較小的池）
                        var allCards = new List<TriadCard>();
                        var cardDB = TriadCardDB.Get();
                        if (cardDB != null && cardDB.cards != null)
                        {
                            for (int idx = 0; idx < cardDB.cards.Count; idx++)
                            {
                                var card = cardDB.cards[idx];
                                if (card != null && card.IsValid())
                                {
                                    allCards.Add(card);
                                }
                            }
                            // 按 OptimizerScore 排序，取前 maxUnknownPoolSizeForOthers 張數值最好的卡牌
                            allCards = allCards.OrderByDescending(c => c.OptimizerScore).Take(maxUnknownPoolSizeForOthers).ToList();
                        }
                        
                        if (deckBlue.deck == null)
                        {
                            deckBlue.deck = new TriadDeck();
                        }
                        deckBlue.deck.unknownCardPool = allCards;
                        deckBlue.deck.UpdateDeckId();
                        // 已移除詳細的填充藍方 unknownCardPool 日誌以減少 log 文件大小
                        
                        // 需要更新可用卡牌，因為 unknownCardPool 已經改變
                        bBlueDeckChanged = true;
                    }
                }
                
                // 如果藍方手牌都是 null（背面），但需要填充 unknownCardPool（如果沒有）
                if (allBlueCardsNull && !bHasOpenRule)
                {
                    if (deckBlue.deck == null || (deckBlue.deck.knownCards.Count == 0 && deckBlue.deck.unknownCardPool.Count == 0))
                    {
                        // 使用 maxUnknownPoolSizeForOthers（藍方對手使用較小的池）
                        var allCards = new List<TriadCard>();
                        var cardDB = TriadCardDB.Get();
                        if (cardDB != null && cardDB.cards != null)
                        {
                            for (int idx = 0; idx < cardDB.cards.Count; idx++)
                            {
                                var card = cardDB.cards[idx];
                                if (card != null && card.IsValid())
                                {
                                    allCards.Add(card);
                                }
                            }
                            // 按 OptimizerScore 排序，取前 maxUnknownPoolSizeForOthers 張數值最好的卡牌
                            allCards = allCards.OrderByDescending(c => c.OptimizerScore).Take(maxUnknownPoolSizeForOthers).ToList();
                        }
                        
                        if (deckBlue.deck == null)
                        {
                            deckBlue.deck = new TriadDeck();
                        }
                        deckBlue.deck.unknownCardPool = allCards;
                        deckBlue.deck.UpdateDeckId();
                        // 已移除詳細的填充藍方 unknownCardPool 日誌以減少 log 文件大小
                        
                        // 需要更新可用卡牌，因為 unknownCardPool 已經改變
                        bBlueDeckChanged = true;
                        updateFlags |= EUpdateFlags.BlueDeck;
                        
                        // 設置 availableCardMask 為 unknownCardPool 的位
                        int numVisibleCards = deckBlue.cards.Length; // 通常是 5
                        int firstUnknownPoolIdx = numVisibleCards + deckBlue.deck.knownCards.Count;
                        int maxUnknownPoolBits = Math.Min(deckBlue.deck.unknownCardPool.Count, Math.Min(10, 31 - firstUnknownPoolIdx));
                        
                        if (maxUnknownPoolBits > 0)
                        {
                            int unknownPoolMask = ((1 << maxUnknownPoolBits) - 1) << firstUnknownPoolIdx;
                            int visibleCardsMask = 0; // 沒有可見卡牌
                            deckBlue.availableCardMask = visibleCardsMask | unknownPoolMask;
                            
                            // 設置 unknownPoolMask
                            deckBlue.unknownPoolMask = ((1 << deckBlue.deck.unknownCardPool.Count) - 1) << firstUnknownPoolIdx;
                            
                            // 已移除詳細的 Blue deck (all hidden, no cardStates) 日誌以減少 log 文件大小
                        }
                    }
                    else if (deckBlue.deck != null && deckBlue.deck.unknownCardPool.Count > 0)
                    {
                        // 如果已經有 unknownCardPool，更新 availableCardMask
                        int numVisibleCards = deckBlue.cards.Length; // 通常是 5
                        int firstUnknownPoolIdx = numVisibleCards + deckBlue.deck.knownCards.Count;
                        int maxUnknownPoolBits = Math.Min(deckBlue.deck.unknownCardPool.Count, Math.Min(10, 31 - firstUnknownPoolIdx));
                        
                        if (maxUnknownPoolBits > 0)
                        {
                            int unknownPoolMask = ((1 << maxUnknownPoolBits) - 1) << firstUnknownPoolIdx;
                            int visibleCardsMask = 0; // 沒有可見卡牌
                            deckBlue.availableCardMask = visibleCardsMask | unknownPoolMask;
                            
                            // 設置 unknownPoolMask
                            deckBlue.unknownPoolMask = ((1 << deckBlue.deck.unknownCardPool.Count) - 1) << firstUnknownPoolIdx;
                            
                            // 已移除詳細的 Blue deck (all hidden, no cardStates, existing pool) 日誌以減少 log 文件大小
                            
                            bBlueDeckChanged = true;
                            updateFlags |= EUpdateFlags.BlueDeck;
                        }
                    }
                }
                
                // 如果藍方手牌不是全部 null，執行正常的更新邏輯
                if (!allBlueCardsNull)
                {
                    bool isMatching = IsDeckMatching(deckBlue, screenGame.blueDeck);
                    // 如果選擇藍方且 availableCardMask 是 0，即使 cards 匹配，也強制更新（可能是之前的更新有問題）
                    bool needsForceUpdate = (!isPlayerRed && deckBlue.availableCardMask == 0);
                    bBlueDeckChanged = bPlayerSwitched || !isMatching || needsForceUpdate;
                    // 已移除詳細的 Blue deck matching check (no cardStates) 日誌以減少 log 文件大小
                    if (bBlueDeckChanged)
                    {
                        updateFlags |= EUpdateFlags.BlueDeck;
                        int availableCardMaskBefore = deckBlue.availableCardMask;
                        
                        // 在更新之前，記錄哪些卡牌在牌桌上（藍方擁有）
                        int cardsOnBoardMask = 0;
                        if (gameState != null && gameState.board != null)
                        {
                            for (int idx = 0; idx < deckBlue.cards.Length; idx++)
                            {
                                if (deckBlue.cards[idx] != null)
                                {
                                    // 檢查牌桌上是否有這張卡牌（藍方擁有）
                                    for (int boardIdx = 0; boardIdx < gameState.board.Length; boardIdx++)
                                    {
                                        if (gameState.board[boardIdx] != null &&
                                            gameState.board[boardIdx].owner == ETriadCardOwner.Blue &&
                                            gameState.board[boardIdx].card == deckBlue.cards[idx])
                                        {
                                            cardsOnBoardMask |= (1 << idx);
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                        
                        deckBlue.UpdateAvailableCards(screenGame.blueDeck, gameState != null ? gameState.board : null, ETriadCardOwner.Blue);
                        
                        // 記錄 UpdateAvailableCards 之後的結果（調試用）
                        int visibleCardsMaskAfterUpdate = deckBlue.availableCardMask & 0x1F; // 只包含可見卡牌（0-4 位）
                        
                        // 調試：檢查哪些卡牌在牌桌上但仍在 availableCardMask 中
                        // 注意：這個檢查必須在 UpdateAvailableCards 之後進行，因為 UpdateAvailableCards 可能沒有正確清除在牌桌上的卡牌
                        if (gameState != null && gameState.board != null)
                        {
                            for (int idx = 0; idx < deckBlue.cards.Length; idx++)
                            {
                                if (deckBlue.cards[idx] != null && (visibleCardsMaskAfterUpdate & (1 << idx)) != 0)
                                {
                                    // 檢查這張卡牌是否在牌桌上（藍方擁有）
                                    for (int boardIdx = 0; boardIdx < gameState.board.Length; boardIdx++)
                                    {
                                        if (gameState.board[boardIdx] != null &&
                                            gameState.board[boardIdx].owner == ETriadCardOwner.Blue &&
                                            gameState.board[boardIdx].card == deckBlue.cards[idx])
                                        {
                                            if (logScan)
                                            {
                                                Logger.WriteLine("  WARNING: Blue card[{0}] ({1}) is on board at position[{2}] but still in availableCardMask! Clearing it.",
                                                    idx, deckBlue.cards[idx].Name.GetCodeName(), boardIdx);
                                            }
                                            visibleCardsMaskAfterUpdate &= ~(1 << idx);
                                            break;
                                        }
                                    }
                                }
                            }
                        }
                        
                        // 如果藍方有 unknownCardPool（無論是紅方還是藍方），添加 unknownCardPool 的位到 availableCardMask
                        if (deckBlue.deck != null && deckBlue.deck.unknownCardPool.Count > 0)
                        {
                            int numVisibleCards = deckBlue.cards.Length; // 通常是 5
                            int firstUnknownPoolIdx = numVisibleCards + deckBlue.deck.knownCards.Count;
                            int maxUnknownPoolBits = Math.Min(deckBlue.deck.unknownCardPool.Count, Math.Min(10, 31 - firstUnknownPoolIdx));
                            
                            if (maxUnknownPoolBits > 0)
                            {
                                int unknownPoolMask = ((1 << maxUnknownPoolBits) - 1) << firstUnknownPoolIdx;
                                // 使用 UpdateAvailableCards 的結果，而不是重新計算 visibleCardsMask
                                // 這樣可以保留 UpdateAvailableCards 已經清除的在牌桌上的卡牌
                                // visibleCardsMaskAfterUpdate 已經在調試代碼中清除了在牌桌上的卡牌
                                int visibleCardsMask = visibleCardsMaskAfterUpdate; // 使用 UpdateAvailableCards 的結果（可能已修正）
                                
                                // 再次確保清除在牌桌上的卡牌（雙重檢查）
                                if (gameState != null && gameState.board != null)
                                {
                                    for (int idx = 0; idx < deckBlue.cards.Length; idx++)
                                    {
                                        if (deckBlue.cards[idx] != null && (visibleCardsMask & (1 << idx)) != 0)
                                        {
                                            // 檢查這張卡牌是否在牌桌上（藍方擁有）
                                            for (int boardIdx = 0; boardIdx < gameState.board.Length; boardIdx++)
                                            {
                                                if (gameState.board[boardIdx] != null &&
                                                    gameState.board[boardIdx].owner == ETriadCardOwner.Blue &&
                                                    gameState.board[boardIdx].card == deckBlue.cards[idx])
                                                {
                                                    visibleCardsMask &= ~(1 << idx); // 清除這張卡牌的位
                                                    if (logScan)
                                                    {
                                                        Logger.WriteLine("  INFO: Blue card[{0}] ({1}) is on board at position[{2}], clearing from availableCardMask.",
                                                            idx, deckBlue.cards[idx].Name.GetCodeName(), boardIdx);
                                                    }
                                                    break;
                                                }
                                            }
                                        }
                                    }
                                }
                                
                                deckBlue.availableCardMask = visibleCardsMask | unknownPoolMask;
                                
                                // 設置 unknownPoolMask
                                deckBlue.unknownPoolMask = ((1 << deckBlue.deck.unknownCardPool.Count) - 1) << firstUnknownPoolIdx;
                                
                                // 已移除詳細的 Blue deck (no cardStates) 日誌以減少 log 文件大小
                            }
                        }
                        
                        // 如果 availableCardMask 減少了，但牌桌上沒有對應的卡牌，可能是暫時沒有識別到
                        // 恢復之前的 availableCardMask 中對應的位（但保留真正已放置的卡牌）
                        if (!isPlayerRed && availableCardMaskBefore > 0 && deckBlue.availableCardMask < availableCardMaskBefore)
                        {
                            int lostMask = availableCardMaskBefore & ~deckBlue.availableCardMask;
                            int shouldKeepMask = lostMask & ~cardsOnBoardMask; // 不在牌桌上的卡牌應該保留
                            if (shouldKeepMask > 0)
                            {
                                deckBlue.availableCardMask |= shouldKeepMask;
                                if (logScan)
                                {
                                    Logger.WriteLine("Blue deck: restored availableCardMask bits {0} (cards not on board but were null in scan)", shouldKeepMask);
                                }
                            }
                        }
                        
                        if (logScan)
                        {
                            // 已移除詳細的 Blue deck UpdateAvailableCards (no cardStates) 日誌以減少 log 文件大小
                            if (deckBlue.availableCardMask == 0)
                            {
                                Logger.WriteLine("WARNING: Blue deck availableCardMask is 0 after UpdateAvailableCards! blueDeck: [{0}], [{1}], [{2}], [{3}], [{4}]",
                                    screenGame.blueDeck[0] != null ? screenGame.blueDeck[0].Name.GetCodeName() : "null",
                                    screenGame.blueDeck[1] != null ? screenGame.blueDeck[1].Name.GetCodeName() : "null",
                                    screenGame.blueDeck[2] != null ? screenGame.blueDeck[2].Name.GetCodeName() : "null",
                                    screenGame.blueDeck[3] != null ? screenGame.blueDeck[3].Name.GetCodeName() : "null",
                                    screenGame.blueDeck[4] != null ? screenGame.blueDeck[4].Name.GetCodeName() : "null");
                            }
                        }
                    }
                }
                else
                {
                    // 如果所有藍方手牌都是 null（背面）
                    if (isPlayerRed && deckBlue.deck != null && deckBlue.deck.unknownCardPool.Count > 0)
                    {
                        // 當選擇紅方時，如果藍方手牌都是背面，更新 availableCardMask 來包含 unknownCardPool
                        int numVisibleCards = deckBlue.cards.Length; // 通常是 5
                        int firstUnknownPoolIdx = numVisibleCards + deckBlue.deck.knownCards.Count;
                        int maxUnknownPoolBits = Math.Min(deckBlue.deck.unknownCardPool.Count, Math.Min(10, 31 - firstUnknownPoolIdx));
                        
                        if (maxUnknownPoolBits > 0)
                        {
                            int unknownPoolMask = ((1 << maxUnknownPoolBits) - 1) << firstUnknownPoolIdx;
                            int visibleCardsMask = 0; // 沒有可見卡牌
                            deckBlue.availableCardMask = visibleCardsMask | unknownPoolMask;
                            
                            // 設置 unknownPoolMask
                            deckBlue.unknownPoolMask = ((1 << deckBlue.deck.unknownCardPool.Count) - 1) << firstUnknownPoolIdx;
                            
                            // 已移除詳細的 Blue deck (opponent, all null, no cardStates) 日誌以減少 log 文件大小
                            
                            bBlueDeckChanged = true;
                            updateFlags |= EUpdateFlags.BlueDeck;
                        }
                    }
                    // 如果所有藍方手牌都是 null，不更新藍方牌組（保持之前的數據）
                }
            }
            
            // 記錄當前的玩家狀態
            lastIsPlayerRed = isPlayerRed;

            gameState.state = ETriadGameState.InProgressBlue;
            gameState.deckBlue = deckBlue;
            gameState.deckRed = deckRed;
            gameState.numCardsPlaced = 0;
            gameState.forcedCardIdx = deckBlue.GetCardIndex(screenGame.forcedBlueCard);

            bool bBoardChanged = false;
            for (int Idx = 0; Idx < gameState.board.Length; Idx++)
            {
                bool bWasNull = gameState.board[Idx] == null;
                bool bIsNull = screenGame.board[Idx] == null;

                if (bWasNull && !bIsNull)
                {
                    bBoardChanged = true;
                    gameState.board[Idx] = new TriadCardInstance(screenGame.board[Idx], screenGame.boardOwner[Idx]);
                    if (logScan) { Logger.WriteLine("  board update: [" + Idx + "] " + gameState.board[Idx].owner + ": " + gameState.board[Idx].card.Name.GetCodeName()); }
                }
                else if (!bWasNull && bIsNull)
                {
                    bBoardChanged = true;
                    gameState.board[Idx] = null;
                }
                else if (!bWasNull && !bIsNull)
                {
                    if (gameState.board[Idx].owner != screenGame.boardOwner[Idx] ||
                        gameState.board[Idx].card != screenGame.board[Idx])
                    {
                        bBoardChanged = true;
                        gameState.board[Idx] = new TriadCardInstance(screenGame.board[Idx], screenGame.boardOwner[Idx]);
                    }
                }

                gameState.numCardsPlaced += (gameState.board[Idx] != null) ? 1 : 0;
            }

            if (bBoardChanged)
            {
                updateFlags |= EUpdateFlags.Board;

                foreach (TriadGameModifier mod in gameSolver.simulation.modifiers)
                {
                    mod.OnScreenUpdate(gameState);
                }
            }

            // start of game, do additional checks when swap rule is active
            if (bHasSwapRule && gameState.numCardsPlaced <= 1)
            {
                updateFlags |= DetectSwapOnGameStart();
            }

            if (logScan)
            {
                Logger.WriteLine("OnNewScan> board:" + (bBoardChanged ? "changed" : "same") +
                    ", blue:" + (bBlueDeckChanged ? "changed" : "same") +
                    ", red:" + (bRedDeckChanged ? "changed" : "same") +
                    ", mods:" + (bModsChanged ? "changed" : "same") +
                    ", continuePrev:" + bContinuesPrevState +
                    " => " + ((updateFlags != EUpdateFlags.None) ? ("UPDATE[" + updateFlags + "]") : "skip"));
            }

            return updateFlags;
        }

        private bool IsDeckMatching(TriadDeckInstanceScreen deckInstance, TriadCard[] cards)
        {
            bool bIsMatching = false;
            if ((deckInstance != null) && (cards != null) && (deckInstance.cards.Length >= cards.Length))
            {
                bIsMatching = true;
                for (int Idx = 0; Idx < cards.Length; Idx++)
                {
                    bIsMatching = bIsMatching && (cards[Idx] == deckInstance.cards[Idx]);
                }
            }

            return bIsMatching;
        }

        private void UpdateAvailableRedCards(TriadDeckInstanceScreen redDeck,
            TriadCard[] screenCardsRed, TriadCard[] screenCardsBlue, TriadCard[] screenBoard,
            TriadCard[] prevCardsBlue, TriadCardInstance[] prevBoard, bool bContinuePrevState, int numCardsPlaced = 0)
        {
            // 如果 unknownCardPool 為空且 knownCards 也為空（通常是"玩家" NPC），填充數值好的卡牌
            // 這確保在計算 availableCardMask 之前，unknownCardPool 已經被填充
            // 注意：限制 unknownCardPool 的大小以避免位掩碼溢出（int 只有 32 位）
            // 對於"玩家" NPC，使用更大的 unknownCardPool（20 張），因為對方（玩家）的卡牌其實是所有卡，完全不知道
            // 但實際上，考慮到 numVisibleCards = 5，maxBits = 31 - 5 = 26，所以 unknownCardPool 最多可以是 26 張
            // 為了安全起見，我們限制為 20 張
            const int maxUnknownPoolSizeForPlayer = 20; // 對於"玩家" NPC，使用 20 張卡牌
            const int maxUnknownPoolSizeForOthers = 10; // 對於其他情況，使用 10 張卡牌
            // 檢查是否需要填充或更新 unknownCardPool（如果為空或小於 maxUnknownPoolSizeForPlayer）
            if (redDeck.deck != null && redDeck.deck.knownCards.Count == 0 && 
                (redDeck.deck.unknownCardPool.Count == 0 || redDeck.deck.unknownCardPool.Count < maxUnknownPoolSizeForPlayer))
            {
                var allCards = new List<TriadCard>();
                var cardDB = TriadCardDB.Get();
                if (cardDB != null && cardDB.cards != null)
                {
                    for (int idx = 0; idx < cardDB.cards.Count; idx++)
                    {
                        var card = cardDB.cards[idx];
                        if (card != null && card.IsValid())
                        {
                            allCards.Add(card);
                        }
                    }
                    // 按 OptimizerScore 排序，取前 maxUnknownPoolSizeForPlayer 張數值最好的卡牌
                    // 因為對方（玩家）的卡牌其實是所有卡，完全不知道，只能通過卡牌上來模擬最佳步
                    allCards = allCards.OrderByDescending(c => c.OptimizerScore).Take(maxUnknownPoolSizeForPlayer).ToList();
                }
                redDeck.deck.unknownCardPool = allCards;
                redDeck.deck.UpdateDeckId();
                // 已移除詳細的 UpdateAvailableRedCards 填充 unknownCardPool 日誌以減少 log 文件大小
            }
            
            // 額外檢查：如果 unknownCardPool 太大，強制限制其大小
            if (redDeck.deck != null && redDeck.deck.unknownCardPool.Count > maxUnknownPoolSizeForPlayer)
            {
                Logger.WriteLine("警告: unknownCardPool 大小 ({0}) 超過限制 ({1})，強制限制為 {1}", 
                    redDeck.deck.unknownCardPool.Count, maxUnknownPoolSizeForPlayer);
                redDeck.deck.unknownCardPool = redDeck.deck.unknownCardPool.Take(maxUnknownPoolSizeForPlayer).ToList();
                redDeck.deck.UpdateDeckId();
            }

            bool bDebugMode = false;
            int hiddenCardId = TriadCardDB.Get().hiddenCard.Id;
            int numVisibleCards = deckRed.cards.Length;

            redDeck.numPlaced = 0;
            if (!bContinuePrevState)
            {
                redDeck.numUnknownPlaced = 0;
            }

            int maxUnknownToUse = redDeck.cards.Length - redDeck.deck.knownCards.Count;
            int firstUnknownPoolIdx = redDeck.cards.Length + redDeck.deck.knownCards.Count;
            if (redDeck.deck.unknownCardPool.Count > 0)
            {
                redDeck.unknownPoolMask = ((1 << redDeck.deck.unknownCardPool.Count) - 1) << firstUnknownPoolIdx;

                for (int Idx = 0; Idx < screenCardsRed.Length; Idx++)
                {
                    if ((screenCardsRed[Idx] != null) && (screenCardsRed[Idx].Id != hiddenCardId) && redDeck.deck.unknownCardPool.Contains(screenCardsRed[Idx]))
                    {
                        redDeck.unknownPoolMask |= (1 << Idx);
                    }
                }
            }

            // 計算 allDeckAvailableMask，確保不會溢出（int 只有 32 位）
            // 限制總位數不超過 31（包括 numVisibleCards）
            int totalDeckSize = redDeck.deck.knownCards.Count + redDeck.deck.unknownCardPool.Count;
            int maxBits = 31 - numVisibleCards; // 確保左移後不會溢出
            
            // 額外檢查：確保 numVisibleCards 是有效的（應該是 5）
            if (numVisibleCards <= 0 || numVisibleCards > 5)
            {
                Logger.WriteLine("警告: numVisibleCards ({0}) 無效，使用默認值 5", numVisibleCards);
                numVisibleCards = 5;
                maxBits = 31 - numVisibleCards;
            }
            
            if (totalDeckSize > maxBits)
            {
                Logger.WriteLine("警告: totalDeckSize ({0}) 超過最大位數 ({1})，將限制為 {1} 以避免溢出 (knownCards: {2}, unknownCardPool: {3}, numVisibleCards: {4})", 
                    totalDeckSize, maxBits, redDeck.deck.knownCards.Count, redDeck.deck.unknownCardPool.Count, numVisibleCards);
                totalDeckSize = maxBits;
            }
            
            // 檢查左移是否會導致溢出
            if (totalDeckSize + numVisibleCards > 31)
            {
                Logger.WriteLine("錯誤: totalDeckSize ({0}) + numVisibleCards ({1}) = {2} > 31，強制限制以避免溢出", 
                    totalDeckSize, numVisibleCards, totalDeckSize + numVisibleCards);
                totalDeckSize = Math.Min(totalDeckSize, 31 - numVisibleCards);
            }
            
            int allDeckAvailableMask = ((1 << totalDeckSize) - 1) << numVisibleCards;
            
            // 已移除詳細的 UpdateAvailableRedCards 日誌以減少 log 文件大小
            // 只在有問題時記錄（見下面的 WARNING 日誌）

            bool bCanCompareWithPrevData = (screenCardsRed.Length == redDeck.cards.Length) && (screenCardsBlue.Length == prevCardsBlue.Length) && (screenBoard.Length == prevBoard.Length);
            if (bCanCompareWithPrevData && !bContinuePrevState)
            {
                // special case: 1st turn

                int numCardsOnBoard = 0;
                for (int Idx = 0; Idx < screenBoard.Length; Idx++)
                {
                    if (screenBoard[Idx] != null)
                    {
                        numCardsOnBoard++;
                    }
                }

                if (numCardsOnBoard <= 1)
                {
                    bCanCompareWithPrevData = true;
                    prevBoard = new TriadCardInstance[screenBoard.Length];
                    prevCardsBlue = new TriadCard[numVisibleCards];
                    deckRed.cards = new TriadCard[numVisibleCards];
                    
                    // 在遊戲開始時，只使用可見卡牌的位掩碼，而不是 allDeckAvailableMask
                    // 因為 allDeckAvailableMask 包含所有 20 張 unknownCardPool，會導致模擬無法完成
                    // 我們應該基於可見卡牌來設置 availableCardMask，然後在需要時添加有限的 unknownCardPool 位
                    int visibleCardsMask = 0;
                    for (int Idx = 0; Idx < screenCardsRed.Length && Idx < numVisibleCards; Idx++)
                    {
                        if (screenCardsRed[Idx] != null && screenCardsRed[Idx].Id != hiddenCardId)
                        {
                            visibleCardsMask |= (1 << Idx);
                        }
                    }
                    
                    // 如果 unknownCardPool 不為空，添加有限的 unknownCardPool 位（最多 20 張，避免溢出）
                    if (redDeck.deck.unknownCardPool.Count > 0)
                    {
                        // 對於"玩家" NPC，使用更大的 unknownCardPool（最多 20 張）
                        int maxUnknownPoolBits = Math.Min(redDeck.deck.unknownCardPool.Count, Math.Min(maxUnknownPoolSizeForPlayer, 31 - firstUnknownPoolIdx));
                        if (maxUnknownPoolBits > 0)
                        {
                            int unknownPoolMask = ((1 << maxUnknownPoolBits) - 1) << firstUnknownPoolIdx;
                            deckRed.availableCardMask = visibleCardsMask | unknownPoolMask;
                            // 已移除詳細的 UpdateAvailableRedCards (1st turn) 日誌以減少 log 文件大小
                        }
                        else
                        {
                            deckRed.availableCardMask = visibleCardsMask;
                            // 已移除詳細的 UpdateAvailableRedCards (1st turn) 日誌以減少 log 文件大小
                        }
                    }
                    else
                    {
                        deckRed.availableCardMask = visibleCardsMask;
                        // 已移除詳細的 UpdateAvailableRedCards (1st turn) 日誌以減少 log 文件大小
                    }
                    
                    deckRed.numPlaced = 0;
                    deckRed.numUnknownPlaced = 0;
                }
                else
                {
                    bCanCompareWithPrevData = false;
                }
            }

            if (bDebugMode)
            {
                Logger.WriteLine("Red deck update, diff mode check... " +
                    "bContinuePrevState:" + bContinuePrevState +
                    ", cards(screen:" + screenCardsRed.Length + ", prev:" + deckRed.cards.Length + ")=" + ((screenCardsRed.Length == deckRed.cards.Length) ? "ok" : "nope") +
                    ", other(screen:" + screenCardsBlue.Length + ", prev:" + prevCardsBlue.Length + ")=" + ((screenCardsBlue.Length == prevCardsBlue.Length) ? "ok" : "nope") +
                    ", board(screen:" + screenBoard.Length + ", prev:" + prevBoard.Length + ")=" + ((screenBoard.Length == prevBoard.Length) ? "ok" : "nope"));
            }

            if (bCanCompareWithPrevData)
            {
                // create diffs, hopefully prev state comes from last turn and is just 2 cards away
                List<int> usedCardsIndices = new List<int>();
                List<TriadCard> usedCardsOther = new List<TriadCard>();

                int numKnownOnHand = 0;
                int numUnknownOnHand = 0;
                int numHidden = 0;
                int numOnHand = 0;
                for (int Idx = 0; Idx < deckRed.cards.Length; Idx++)
                {
                    if (screenCardsRed[Idx] == null)
                    {
                        TriadCard prevCard = deckRed.cards[Idx];
                        if ((prevCard != null) && (prevCard.Id != hiddenCardId))
                        {
                            if (bDebugMode) { Logger.WriteLine("  card[" + Idx + "]:" + prevCard.Name.GetCodeName() + " => mark as used, disappeared from prev state"); }
                            usedCardsIndices.Add(Idx);
                        }

                        deckRed.availableCardMask &= ~(1 << Idx);
                        deckRed.numPlaced++;
                    }
                    else
                    {
                        if (screenCardsRed[Idx].Id != hiddenCardId)
                        {
                            bool bIsUnknown = (deckRed.unknownPoolMask & (1 << Idx)) != 0;
                            numUnknownOnHand += bIsUnknown ? 1 : 0;
                            numKnownOnHand += bIsUnknown ? 0 : 1;
                            numOnHand++;
                            deckRed.availableCardMask |= (1 << Idx);

                            int knownCardIdx = deckRed.deck.knownCards.IndexOf(screenCardsRed[Idx]);
                            int unknownCardIdx = deckRed.deck.unknownCardPool.IndexOf(screenCardsRed[Idx]);
                            if (knownCardIdx >= 0)
                            {
                                deckRed.availableCardMask &= ~(1 << (knownCardIdx + deckRed.cards.Length));
                            }
                            else if (unknownCardIdx >= 0)
                            {
                                deckRed.availableCardMask &= ~(1 << (unknownCardIdx + deckRed.cards.Length + deckRed.deck.knownCards.Count));
                            }

                            if (bDebugMode)
                            {
                                TriadCard cardOb = screenCardsRed[Idx];
                                Logger.WriteLine(" card[" + Idx + "]:" + (cardOb != null ? cardOb.Name.GetCodeName() : "??") +
                                    " => numUnknown:" + numUnknownOnHand + ", numKnown:" + numKnownOnHand + ", numHidden:" + numHidden);
                            }
                        }
                        else
                        {
                            numHidden++;
                        }
                    }
                }

                for (int Idx = 0; Idx < prevCardsBlue.Length; Idx++)
                {
                    if ((prevCardsBlue[Idx] != null) && (screenCardsBlue[Idx] == null))
                    {
                        usedCardsOther.Add(prevCardsBlue[Idx]);
                        if (bDebugMode) { Logger.WriteLine("  blue[" + Idx + "]:" + prevCardsBlue[Idx].Name.GetCodeName() + " => mark as used"); }
                    }
                }

                for (int Idx = 0; Idx < prevBoard.Length; Idx++)
                {
                    TriadCard testCard = screenBoard[Idx];
                    if ((prevBoard[Idx] == null || prevBoard[Idx].card == null) && (testCard != null))
                    {
                        int testCardIdx = deckRed.GetCardIndex(testCard);
                        if (!usedCardsOther.Contains(testCard) && (testCardIdx >= 0))
                        {
                            usedCardsIndices.Add(testCardIdx);
                            if (bDebugMode) { Logger.WriteLine("  card[" + testCardIdx + "]:" + testCard.Name.GetCodeName() + " => mark as used, appeared on board[" + Idx + "], not used by blue"); }
                        }
                    }
                }

                Array.Copy(screenCardsRed, deckRed.cards, 5);

                for (int Idx = 0; Idx < usedCardsIndices.Count; Idx++)
                {
                    int cardMask = 1 << usedCardsIndices[Idx];
                    deckRed.availableCardMask &= ~cardMask;

                    bool bIsUnknownPool = (deckRed.unknownPoolMask & cardMask) != 0;
                    if (bIsUnknownPool)
                    {
                        deckRed.numUnknownPlaced++;
                    }

                    if (bDebugMode)
                    {
                        TriadCard cardOb = deckRed.GetCard(usedCardsIndices[Idx]);
                        Logger.WriteLine(" card[" + usedCardsIndices[Idx] + "]:" + (cardOb != null ? cardOb.Name.GetCodeName() : "??") + " => used");
                    }
                }

                if ((numHidden == 0) && ((numOnHand + deckRed.numPlaced) == numVisibleCards))
                {
                    deckRed.availableCardMask &= (1 << numVisibleCards) - 1;
                    if (bDebugMode) { Logger.WriteLine("   all cards are on hand and visible"); }
                }
                else if ((deckRed.numUnknownPlaced + numUnknownOnHand) >= maxUnknownToUse ||
                    ((numKnownOnHand >= (numVisibleCards - maxUnknownToUse)) && (numHidden == 0)))
                {
                    deckRed.availableCardMask &= (1 << (numVisibleCards + deckRed.deck.knownCards.Count)) - 1;

                    if (bDebugMode)
                    {
                        Logger.WriteLine("   removing all unknown cards, numUnknownPlaced:" + deckRed.numUnknownPlaced +
                            ", numUnknownOnHand:" + numUnknownOnHand + ", numKnownOnHand:" + numKnownOnHand +
                            ", numHidden:" + numHidden + ", maxUnknownToUse:" + maxUnknownToUse);
                    }
                }
                else
                {
                    // 根據已放置的卡牌數量，動態減少 unknownCardPool 的位數
                    // 如果已經放置了卡牌（numCardsPlaced >= 1），應該減少 unknownCardPool 的位數，避免模擬無法完成
                    if (numCardsPlaced >= 1 && redDeck.deck.unknownCardPool.Count > 0)
                    {
                        // 計算剩餘需要放置的卡牌數量（假設 board 大小為 9）
                        int remainingCards = 9 - numCardsPlaced;
                        // 計算紅方還需要放置的卡牌數量（假設是輪流放置）
                        // 如果 numCardsPlaced 是奇數，說明紅方剛下完，下次輪到藍方，所以紅方還需要 (remainingCards + 1) / 2 張
                        // 如果 numCardsPlaced 是偶數，說明藍方剛下完，下次輪到紅方，所以紅方還需要 remainingCards / 2 張
                        int redCardsRemaining = (numCardsPlaced % 2 == 0) ? (remainingCards + 1) / 2 : remainingCards / 2;
                        
                        // 限制 unknownCardPool 的位數：
                        // 1. 當 numCardsPlaced <= 3 時，使用非常嚴格的限制（最多 3 張，確保模擬能夠完成）
                        // 2. 當 numCardsPlaced > 3 時，根據剩餘卡牌數量計算
                        int minUnknownPoolBits = 3;
                        int maxUnknownPoolBitsLimit;
                        
                        if (numCardsPlaced <= 3)
                        {
                            // 早期階段，使用非常嚴格的限制（最多 3 張）
                            maxUnknownPoolBitsLimit = 3;
                        }
                        else
                        {
                            // 後期階段，根據剩餘卡牌數量計算
                            maxUnknownPoolBitsLimit = Math.Max(minUnknownPoolBits, redCardsRemaining + 2);
                        }
                        
                        int maxUnknownPoolBits = Math.Min(maxUnknownPoolBitsLimit, Math.Min(redDeck.deck.unknownCardPool.Count, 31 - firstUnknownPoolIdx));
                        if (maxUnknownPoolBits < redDeck.deck.unknownCardPool.Count)
                        {
                            // 清除超出限制的 unknownCardPool 位
                            int allowedUnknownPoolMask = ((1 << maxUnknownPoolBits) - 1) << firstUnknownPoolIdx;
                            int currentUnknownPoolMask = ((1 << redDeck.deck.unknownCardPool.Count) - 1) << firstUnknownPoolIdx;
                            int excessUnknownPoolMask = currentUnknownPoolMask & ~allowedUnknownPoolMask;
                            deckRed.availableCardMask &= ~excessUnknownPoolMask;
                            
                            if (bDebugMode)
                            {
                                Logger.WriteLine("   reducing unknownCardPool bits: numCardsPlaced={0}, redCardsRemaining={1}, maxUnknownPoolBits={2}, clearing mask=0x{3:X8}", 
                                    numCardsPlaced, redCardsRemaining, maxUnknownPoolBits, excessUnknownPoolMask);
                            }
                        }
                    }
                }
            }
            else
            {
                // TriadDeckInstanceScreen is mostly stateless (created from scratch on screen capture)
                // this makes guessing which cards were placed hard, especially when there's no good
                // history data to compare with. 
                // Ignore board data here, cards could be placed by blue and are still available for red deck

                deckRed.UpdateAvailableCards(screenCardsRed, gameState != null ? gameState.board : null, ETriadCardOwner.Red);
                
                // 當無法比較前一個狀態時，我們應該只使用可見卡牌的位掩碼
                // 而不是 allDeckAvailableMask（包含所有 unknownCardPool）
                // 因為 allDeckAvailableMask 會導致模擬認為紅方有太多卡牌可用，導致模擬無法完成
                // 我們應該基於可見卡牌來設置 availableCardMask，然後在需要時添加 unknownCardPool 的位
                
                // 首先，確保 availableCardMask 只包含可見卡牌（UpdateAvailableCards 已經設置了）
                int visibleCardsMask = deckRed.availableCardMask; // 這應該只包含可見卡牌（0-4 位）
                
                // 如果 unknownCardPool 不為空，我們需要添加 unknownCardPool 的位
                // 但我們應該限制 unknownCardPool 的大小，以避免位掩碼溢出
                if (redDeck.deck.unknownCardPool.Count > 0)
                {
                    // 計算 unknownCardPool 的位掩碼（重用 firstUnknownPoolIdx）
                    int maxUnknownPoolBits = Math.Min(redDeck.deck.unknownCardPool.Count, 31 - firstUnknownPoolIdx);
                    
                    if (maxUnknownPoolBits > 0)
                    {
                        // 只添加 unknownCardPool 的位，而不是所有位
                        int unknownPoolMask = ((1 << maxUnknownPoolBits) - 1) << firstUnknownPoolIdx;
                        deckRed.availableCardMask = visibleCardsMask | unknownPoolMask;
                        
                        // 已移除詳細的 UpdateAvailableRedCards (no prev data) 日誌以減少 log 文件大小
                    }
                    else
                    {
                        // 如果 unknownCardPool 太大，只使用可見卡牌
                        deckRed.availableCardMask = visibleCardsMask;
                        // 已移除詳細的 UpdateAvailableRedCards (no prev data) 日誌以減少 log 文件大小
                    }
                }
                else
                {
                    // 沒有 unknownCardPool，只使用可見卡牌
                    deckRed.availableCardMask = visibleCardsMask;
                }
            }

            if (bDebugMode)
            {
                redDeck.LogAvailableCards("Red deck");
            }
        }

        public void UpdatePlayerDeck(TriadDeck playerDeck)
        {
            playerDeckPattern = playerDeck.knownCards.ToArray();
        }

        private bool FindSwappedCard(TriadCard[] screenCards, TriadCard[] expectedCards, TriadDeckInstanceScreen otherDeck, out int swappedCardIdx, out int swappedOtherIdx, out TriadCard swappedCard)
        {
            swappedCardIdx = -1;
            swappedOtherIdx = -1;
            swappedCard = null;
            TriadCard swappedBlueCard = null;

            int numDiffs = 0;
            int numPotentialSwaps = 0;
            for (int Idx = 0; Idx < screenCards.Length; Idx++)
            {
                if ((screenCards[Idx] != expectedCards[Idx]) && (screenCards[Idx] != null))
                {
                    numDiffs++;
                    swappedCardIdx = Idx;
                    swappedOtherIdx = otherDeck.GetCardIndex(screenCards[Idx]);
                    swappedBlueCard = screenCards[Idx];
                    swappedCard = expectedCards[Idx];
                    Logger.WriteLine("FindSwappedCard[" + Idx + "]: screen:" + screenCards[Idx].Name.GetCodeName() + ", expected:" + expectedCards[Idx].Name.GetCodeName() + ", redIdxScreen:" + swappedOtherIdx);

                    if (swappedOtherIdx >= 0)
                    {
                        numPotentialSwaps++;
                    }
                }
            }

            bool bHasSwapped = (numDiffs == 1) && (numPotentialSwaps == 1);
            Logger.WriteLine("FindSwappedCard: blue[" + swappedCardIdx + "]:" + (swappedBlueCard != null ? swappedBlueCard.Name.GetCodeName() : "??") +
                " <=> red[" + swappedOtherIdx + "]:" + (swappedCard != null ? swappedCard.Name.GetCodeName() : "??") +
                ", diffs:" + numDiffs + ", potentialSwaps:" + numPotentialSwaps +
                " => " + (bHasSwapped ? "SWAP" : "ignore"));

            return bHasSwapped;
        }

        private bool FindSwappedCardVisible(TriadCard[] screenCards, TriadCardInstance[] board, TriadDeckInstanceScreen otherDeck, out int swappedCardIdx, out int swappedOtherIdx, out TriadCard swappedCard)
        {
            swappedCardIdx = -1;
            swappedOtherIdx = -1;
            swappedCard = null;

            int numDiffs = 0;
            int numOnHand = 0;

            int hiddenCardId = TriadCardDB.Get().hiddenCard.Id;
            for (int Idx = 0; Idx < otherDeck.cards.Length; Idx++)
            {
                if (otherDeck.cards[Idx] != null && otherDeck.cards[Idx].Id != hiddenCardId)
                {
                    // find in source deck, not in instance
                    int cardIdx = otherDeck.deck.GetCardIndex(otherDeck.cards[Idx]);
                    if (cardIdx < 0)
                    {
                        swappedOtherIdx = Idx;
                        swappedCard = otherDeck.cards[Idx];
                        for (int ScreenIdx = 0; ScreenIdx < screenCards.Length; ScreenIdx++)
                        {
                            cardIdx = otherDeck.deck.GetCardIndex(screenCards[ScreenIdx]);
                            if (cardIdx >= 0)
                            {
                                swappedCardIdx = ScreenIdx;
                                numDiffs++;
                            }
                        }
                    }
                }

                numOnHand += (otherDeck.cards[Idx] != null) ? 1 : 0;
            }

            bool bBoardMode = false;
            if (numOnHand < screenCards.Length)
            {
                for (int Idx = 0; Idx < board.Length; Idx++)
                {
                    if (board[Idx] != null && board[Idx].owner == ETriadCardOwner.Red)
                    {
                        // find in source deck, not in instance
                        int cardIdx = otherDeck.deck.GetCardIndex(board[Idx].card);
                        if (cardIdx < 0)
                        {
                            swappedCard = board[Idx].card;
                            swappedOtherIdx = 100;                  // something way outside, it's not going to be used directly as card was already placed

                            for (int ScreenIdx = 0; ScreenIdx < screenCards.Length; ScreenIdx++)
                            {
                                cardIdx = otherDeck.deck.GetCardIndex(screenCards[ScreenIdx]);
                                if (cardIdx >= 0)
                                {
                                    swappedCardIdx = ScreenIdx;
                                    bBoardMode = true;
                                    numDiffs++;
                                }
                            }
                        }
                    }
                }
            }

            bool bHasSwapped = (numDiffs == 1);
            Logger.WriteLine("FindSwappedCardVisible: blue[" + swappedCardIdx + "]:" + (swappedCardIdx >= 0 ? screenCards[swappedCardIdx].Name.GetCodeName() : "??") +
                " <=> red[" + swappedOtherIdx + "]:" + (swappedCard != null ? swappedCard.Name.GetCodeName() : "??") +
                ", boardMode:" + bBoardMode + ", diffs:" + numDiffs + " => " + (bHasSwapped ? "SWAP" : "ignore"));

            return bHasSwapped;
        }

        private TriadCard[] FindCommonCards(List<TriadCard[]> deckHistory)
        {
            TriadCard[] result = null;
            if (deckHistory.Count > 1)
            {
                result = new TriadCard[deckHistory[0].Length];
                for (int SlotIdx = 0; SlotIdx < result.Length; SlotIdx++)
                {
                    Dictionary<TriadCard, int> slotCounter = new Dictionary<TriadCard, int>();
                    TriadCard bestSlotCard = null;
                    int bestSlotCount = 0;

                    for (int HistoryIdx = 0; HistoryIdx < deckHistory.Count; HistoryIdx++)
                    {
                        TriadCard testCard = deckHistory[HistoryIdx][SlotIdx];
                        if (slotCounter.ContainsKey(testCard))
                        {
                            slotCounter[testCard] += 1;
                        }
                        else
                        {
                            slotCounter.Add(testCard, 1);
                        }

                        if (slotCounter[testCard] > bestSlotCount)
                        {
                            bestSlotCount = slotCounter[testCard];
                            bestSlotCard = testCard;
                        }
                    }

                    Logger.WriteLine("FindCommonCards[" + SlotIdx + "]: " + bestSlotCard.Name.GetCodeName() + " x" + bestSlotCount + (bestSlotCount < 2 ? " => not enough to decide!" : ""));
                    if (bestSlotCount >= 2)
                    {
                        result[SlotIdx] = bestSlotCard;
                    }
                    else
                    {
                        result = null;
                        break;
                    }
                }
            }

            return result;
        }

        private EUpdateFlags DetectSwapOnGameStart()
        {
            EUpdateFlags updateFlags = EUpdateFlags.None;

            deckRed.SetSwappedCard(null, -1);

            for (int Idx = 0; Idx < deckBlue.cards.Length; Idx++)
            {
                if (deckBlue.cards[Idx] == null)
                {
                    Logger.WriteLine("DetectSwapOnGameStart: found empty blue card, skipping");
                    return updateFlags;
                }
            }

            bool bDetectedSuddenDeath = bHasRestartRule && IsSuddenDeathRestart(deckRed);
            if (bDetectedSuddenDeath)
            {
                Logger.WriteLine(">> ignore swap checks");
                return updateFlags;
            }

            // store initial blue deck
            {
                if (blueDeckHistory.Count > 10)
                {
                    blueDeckHistory.RemoveAt(0);
                }

                TriadCard[] copyCards = new TriadCard[deckBlue.cards.Length];
                Array.Copy(deckBlue.cards, copyCards, copyCards.Length);

                blueDeckHistory.Add(copyCards);
                Logger.WriteLine("Storing blue deck at[" + blueDeckHistory.Count + "]: " + deckBlue);
            }

            int blueSwappedCardIdx = -1;
            int redSwappedCardIdx = -1;
            TriadCard blueSwappedCard = null;
            bool bHasSwappedCard = FindSwappedCardVisible(deckBlue.cards, gameState.board, deckRed, out blueSwappedCardIdx, out redSwappedCardIdx, out blueSwappedCard);
            if (!bHasSwappedCard)
            {
                bHasSwappedCard = FindSwappedCard(deckBlue.cards, playerDeckPattern, deckRed, out blueSwappedCardIdx, out redSwappedCardIdx, out blueSwappedCard);
                if (!bHasSwappedCard)
                {
                    TriadCard[] commonCards = FindCommonCards(blueDeckHistory);
                    if (commonCards != null)
                    {
                        bHasSwappedCard = FindSwappedCard(deckBlue.cards, commonCards, deckRed, out blueSwappedCardIdx, out redSwappedCardIdx, out blueSwappedCard);
                    }
                }
            }

            if (bHasSwappedCard)
            {
                // deck blue doesn't need updates, it already has all cards visible
                // deck red needs to know which card is not longer available and which one is new
                deckRed.SetSwappedCard(blueSwappedCard, redSwappedCardIdx);
                swappedBlueCardIdx = blueSwappedCardIdx;
                updateFlags |= EUpdateFlags.SwapHints;
            }
            else
            {
                swappedBlueCardIdx = -1;
                updateFlags |= EUpdateFlags.SwapWarning;
            }

            return updateFlags;
        }

        private bool IsSuddenDeathRestart(TriadDeckInstanceScreen deck)
        {
            // sudden death: all red cards visible, not matching npc deck at all
            int numMismatchedCards = 0;
            int numVisibleCards = 0;
            int hiddenCardId = TriadCardDB.Get().hiddenCard.Id;

            for (int Idx = 0; Idx < deck.cards.Length; Idx++)
            {
                int npcCardIdx = deck.deck.GetCardIndex(deck.cards[Idx]);
                if (npcCardIdx < 0)
                {
                    numMismatchedCards++;
                }

                if (deck.cards[Idx] != null && deck.cards[Idx].Id != hiddenCardId)
                {
                    numVisibleCards++;
                }
            }

            bool bHasOpenAndMismatched = (numVisibleCards >= 4 && numMismatchedCards > 1);
            bool bHasOpenAndShouldnt = (numVisibleCards >= 4 && !bHasOpenRule);

            Logger.WriteLine("IsSuddenDeathRestart? numMismatchedCards:" + numMismatchedCards + ", numVisibleCards:" + numVisibleCards);
            return bHasOpenAndMismatched || bHasOpenAndShouldnt;
        }
    }
}
