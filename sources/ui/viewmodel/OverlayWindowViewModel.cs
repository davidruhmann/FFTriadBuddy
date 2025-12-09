using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MgAl2O4.Utils;

namespace FFTriadBuddy.UI
{
    public class OverlayWindowViewModel : LocalizedViewModel, IOverlayWindowViewModel
    {
        public MainWindowViewModel MainWindow { get; private set; }

        public TriadGameScreenMemory ScreenMemory = new TriadGameScreenMemory();
        private ScreenAnalyzer ScreenAnalyzer;

        public class ScreenCoordVM
        {
            public enum Mode
            {
                Default,
                SwapWarning,
                CapturePanel,
                AdjustedCapturePanel,
            }

            public System.Drawing.Point ScreenCoords { get; set; }
            public System.Drawing.Size ScreenSize { get; set; }
            public float Duration { get; set; }
            public Mode DrawMode { get; set; }
        }

        public class ScreenCardVM : ScreenCoordVM
        {
            public enum SolverResult
            {
                Win,
                Draw,
                Lose,
            }

            public SolverResult Result { get; set; }
        }

        public class ScreenCactpotVM : ScreenCoordVM
        {
            public enum LineType
            {
                Horizontal,
                Vertical,
                DiagSE,
                DiagSW,
            }

            public LineType Line { get; set; }
        }

        public class BoardInfoVM : BaseViewModel
        {
            private CardViewModel card;
            public CardViewModel Card { get => card; set => PropertySetAndNotify(value, ref card); }

            private int cactpotNum = 0;
            public int CactpotNum { get => cactpotNum; set => PropertySetAndNotify(value, ref cactpotNum); }
        }

        private ScreenCoordVM markerCapturePanel;
        public ScreenCoordVM MarkerCapturePanel { get => markerCapturePanel; set => PropertySetAndNotify(value, ref markerCapturePanel); }
        private bool canMoveCapturePanelOnScan;

        private ScreenCoordVM markerSwapWarning;
        public ScreenCoordVM MarkerSwapWarning { get => markerSwapWarning; set => PropertySetAndNotify(value, ref markerSwapWarning); }

        private ScreenCoordVM markerSwapCard;
        public ScreenCoordVM MarkerSwapCard { get => markerSwapCard; set => PropertySetAndNotify(value, ref markerSwapCard); }

        private ScreenCoordVM markerCactpotCircle;
        public ScreenCoordVM MarkerCactpotCircle { get => markerCactpotCircle; set => PropertySetAndNotify(value, ref markerCactpotCircle); }

        private ScreenCardVM markerDeck;
        public ScreenCardVM MarkerDeck { get => markerDeck; set => PropertySetAndNotify(value, ref markerDeck); }

        private ScreenCardVM markerBoard;
        public ScreenCardVM MarkerBoard { get => markerBoard; set => PropertySetAndNotify(value, ref markerBoard); }

        private ScreenCactpotVM markerCactpotLine;
        public ScreenCactpotVM MarkerCactpotLine { get => markerCactpotLine; set => PropertySetAndNotify(value, ref markerCactpotLine); }

        private int lastNumCardsPlaced = -1; // 跟踪上次的牌桌卡牌数量，用于检测牌桌变化
        private int lastSuggestedBoardPos = -1; // 跟踪上次建議的牌桌位置索引
        private int lastSuggestedCardIdx = -1; // 跟踪上次建議的卡牌索引

        public DeckViewModel BlueDeck { get; } = new DeckViewModel() { IsShowingDetails = false };
        public DeckViewModel RedDeck { get; } = new DeckViewModel() { IsShowingDetails = false };
        public CardCollectionViewModel RedKnownCards { get; } = new CardCollectionViewModel();
        public CardCollectionViewModel RedUnknownCards { get; } = new CardCollectionViewModel();

        public BulkObservableCollection<BoardInfoVM> Board { get; } = new BulkObservableCollection<BoardInfoVM>();

        private int scanId;
        public int ScanId { get => scanId; set { PropertySetAndNotify(value, ref scanId); OnPropertyChanged("DescScanId"); } }
        public string DescScanId => string.Format(loc.strings.OverlayForm_Details_ScanId, scanId);

        private int numRedPlaced;
        public int NumRedPlaced { get => numRedPlaced; set { PropertySetAndNotify(value, ref numRedPlaced); OnPropertyChanged("DescRedPlaced"); } }
        public string DescRedPlaced => string.Format(loc.strings.OverlayForm_Details_RedPlacedAll, numRedPlaced);

        private int numRedVarPlaced;
        public int NumRedVarPlaced { get => numRedVarPlaced; set { PropertySetAndNotify(value, ref numRedVarPlaced); OnPropertyChanged("DescRedVarPlaced"); } }
        public string DescRedVarPlaced => string.Format(loc.strings.OverlayForm_Details_RedPlacedVariable, numRedVarPlaced);

        private string descNpc;
        public string DescNpc { get => descNpc; set => PropertySetAndNotify(value, ref descNpc); }

        private string descRules;
        public string DescRules { get => descRules; set => PropertySetAndNotify(value, ref descRules); }

        private string descAnalyzerState;
        public string DescAnalyzerState { get => descAnalyzerState; set => PropertySetAndNotify(value, ref descAnalyzerState); }

        private BitmapSource analyzerStateIcon;
        public BitmapSource AnalyzerStateIcon { get => analyzerStateIcon; set => PropertySetAndNotify(value, ref analyzerStateIcon); }

        private bool useAutoScan = true; // 預設啟用自動掃描
        public bool UseAutoScan
        {
            get => useAutoScan;
            set
            {
                PropertySetAndNotify(value, ref useAutoScan);
                if (!value)
                {
                    DisableAutoScanTimers();
                }
            }
        }

        private bool isAutoScanActive;
        public bool IsAutoScanActive { get => isAutoScanActive; set => PropertySetAndNotify(value, ref isAutoScanActive); }

        private bool useDetails = true; // 預設展開詳情
        public bool UseDetails
        {
            get => useDetails;
            set
            {
                if (value != useDetails)
                {
                    PropertySetAndNotify(value, ref useDetails);
                }

                OnPropertyChanged("ShowDetailsDeck");
                OnPropertyChanged("ShowDetailsBoard");
            }
        }
        public bool ShowDetailsDeck => (ScreenAnalyzer == null) || (useDetails && (ScreenAnalyzer?.activeScanner is ScannerTriad));
        public bool ShowDetailsBoard => (ScreenAnalyzer == null) || useDetails;

        // 從 PageScreenshotViewModel 讀取玩家選擇
        public bool IsPlayerRed => MainWindow?.PageScreenshot?.IsPlayerRed ?? false;

        // 公共方法：當玩家選擇改變時調用此方法來更新 UI 和重新計算
        public void NotifyPlayerSideChanged()
        {
            OnPropertyChanged("IsPlayerRed");
            // 如果覆蓋窗口正在顯示，重新計算建議
            if (ScreenAnalyzer?.activeScanner is ScannerTriad)
            {
                UpdateScreenState();
            }
        }

        private Dictionary<Icon, BitmapSource> cachedIcons = new Dictionary<Icon, BitmapSource>();
        private DispatcherTimer timerAutoScan;
        private DispatcherTimer timerAutoScanUpkeep;
        private Stopwatch perfTimer = new Stopwatch();
        private bool canStopAutoCapture = true;
        private bool canRunAutoCapture = false;

        public ICommand CommandCapture { get; private set; }
        public ICommand CommandToggleDetails { get; private set; }

        public string OverlayForm_Capture_AutoScan => loc.strings.OverlayForm_Capture_AutoScan;
        public string OverlayForm_Capture_Button => loc.strings.OverlayForm_Capture_Button;
        public string OverlayForm_Capture_Details => loc.strings.OverlayForm_Capture_Details;
        public string OverlayForm_Capture_Status => loc.strings.OverlayForm_Capture_Status;
        public string OverlayForm_CardInfo_Swapped => loc.strings.OverlayForm_CardInfo_Swapped;
        public string OverlayForm_DeckInfo_Mismatch => loc.strings.OverlayForm_DeckInfo_Mismatch;
        public string OverlayForm_Details_RedDeck => loc.strings.OverlayForm_Details_RedDeck;
        public string OverlayForm_Details_RedInfo => loc.strings.OverlayForm_Details_RedInfo;

        public OverlayWindowViewModel()
        {
            // design time only
        }

        public OverlayWindowViewModel(MainWindowViewModel mainVM)
        {
            MainWindow = mainVM;
            ScreenAnalyzer = mainVM.PageScreenshot.ScreenAnalyzer;

            for (int idx = 0; idx < 9; idx++)
            {
                Board.Add(new BoardInfoVM() { Card = new CardViewModel() { IsShowingDetails = false } });
            }

            CommandCapture = new RelayCommand<object>(CommandCapureFunc);
            CommandToggleDetails = new RelayCommand<bool>((wantsDetails) => UseDetails = wantsDetails);

            mainVM.GameModel.OnDeckChanged += (deck) => ScreenMemory.UpdatePlayerDeck(deck);
            mainVM.GameModel.OnNpcChanged += GameModel_OnNpcChanged;
            ScreenMemory.UpdatePlayerDeck(mainVM.GameModel.PlayerDeck);
            GameModel_OnNpcChanged(mainVM.GameModel.Npc);

            timerAutoScanUpkeep = new DispatcherTimer() { Interval = TimeSpan.FromSeconds(15) };
            timerAutoScanUpkeep.Tick += TimerAutoScanUpkeep_Tick;

            timerAutoScan = new DispatcherTimer() { Interval = TimeSpan.FromSeconds(0.25) };
            timerAutoScan.Tick += TimerAutoScan_Tick;

            // 確保預設值被正確設置並通知 UI
            OnPropertyChanged("UseDetails");
            OnPropertyChanged("ShowDetailsDeck");
            OnPropertyChanged("ShowDetailsBoard");

            UpdateAutoScanState();
        }

        public override void RefreshLocalization()
        {
            base.RefreshLocalization();

            UpdateAnalyzerDesc();
            UpdateCachedText();
            OnPropertyChanged("DescRedPlaced");
            OnPropertyChanged("DescRedVarPlaced");
        }

        private void GameModel_OnNpcChanged(TriadNpc npcOb)
        {
            UpdateAnalyzerDesc();
            UpdateCachedText();
        }

        private void CommandCapureFunc(object dummyParam)
        {
            // 啟用調試模式並保存帶有偵測框框的圖像
            ScreenAnalyzer.DoWork(ScreenAnalyzer.EMode.Default | ScreenAnalyzer.EMode.DebugSaveMarkup);

            UpdateScreenState();
            MainWindow.PageScreenshot.UpdateState();
        }

        public void OnOverlayActive()
        {
            UpdateAnalyzerDesc();

            // multi monitor setup: make sure that overlay and game and on the same monitor
            var screenBounds = ViewModelServices.OverlayWindow.GetScreenBounds(ScreenAnalyzer != null ? ScreenAnalyzer.screenReader.GetCachedGameWindow() : Rectangle.Empty);
            var newMarker = new ScreenCoordVM()
            {
                DrawMode = ScreenCoordVM.Mode.CapturePanel,
                ScreenCoords = new System.Drawing.Point(screenBounds.X + (int)screenBounds.Width / 2, screenBounds.Y + screenBounds.Bottom)
            };
            MarkerCapturePanel = newMarker;

            // allow one time auto placement on successful scan
            canMoveCapturePanelOnScan = true;
        }

        public void UpdateScreenState(bool debugMode = false)
        {
            // refresh details (depended on scanner)
            UseDetails = useDetails;

            if (ScreenAnalyzer.GetCurrentState() != ScreenAnalyzer.EState.NoErrors)
            {
                Logger.WriteLine("Capture failed: " + ScreenAnalyzer.GetCurrentState());
                UpdateAnalyzerDesc();
                return;
            }

            ScanId++;
            Logger.WriteLine("Capture scanId:{0}", ScanId);

            // multi monitor setup: make sure that overlay and game and on the same monitor
            Rectangle gameWindowRect = ScreenAnalyzer.screenReader.GetCachedGameWindow();
            ViewModelServices.OverlayWindow.OnProcessingGameWindow(gameWindowRect, out bool invalidatedPositions);
            if (invalidatedPositions)
            {
                canMoveCapturePanelOnScan = true;
            }

            Rectangle boardBox = Rectangle.Empty;
            var settingsDB = PlayerSettingsDB.Get();

            var updateFlags = TriadGameScreenMemory.EUpdateFlags.None;
            if (ScreenAnalyzer.activeScanner is ScannerTriad)
            {
                boardBox = ScreenAnalyzer.scannerTriad.GetBoardBox();

                bool isPlayerRed = IsPlayerRed;
                // 不再需要 skipBlueDeckScan，因為紅方也需要辨識藍方手牌（如果是背面則跳過）

                // solver logic
                updateFlags = ScreenMemory.OnNewScan(ScreenAnalyzer.scannerTriad.cachedGameState, MainWindow.GameModel.Npc, isPlayerRed, ScreenAnalyzer.scannerTriad.cachedCardState);
                
                // 檢查是否已經有屏幕掃描數據，如果沒有則跳過計算（避免在 Game.Reset 時觸發模擬）
                if (ScreenAnalyzer.scannerTriad.cachedGameState == null)
                {
                    return;
                }
                
                // 即使 updateFlags == None，也應該更新 availableCardMask（特別是當牌桌狀態改變時）
                // 這確保 availableCardMask 始終反映當前狀態，即使沒有其他變化
                if (updateFlags == TriadGameScreenMemory.EUpdateFlags.None && ScreenAnalyzer.scannerTriad.cachedGameState != null)
                {
                    // 檢查牌桌是否有變化（即使 OnNewScan 返回 skip）
                    bool boardChanged = false;
                    if (ScreenMemory.gameState != null && ScreenMemory.gameState.board != null && ScreenAnalyzer.scannerTriad.cachedGameState.board != null)
                    {
                        for (int idx = 0; idx < ScreenMemory.gameState.board.Length && idx < ScreenAnalyzer.scannerTriad.cachedGameState.board.Length; idx++)
                        {
                            bool wasNull = ScreenMemory.gameState.board[idx] == null;
                            bool isNull = ScreenAnalyzer.scannerTriad.cachedGameState.board[idx] == null;
                            if (wasNull != isNull)
                            {
                                boardChanged = true;
                                break;
                            }
                        }
                    }
                    
                    // 如果牌桌改變了，強制更新 availableCardMask
                    if (boardChanged && !isPlayerRed && ScreenMemory.deckBlue != null)
                    {
                        ScreenMemory.deckBlue.UpdateAvailableCards(
                            ScreenAnalyzer.scannerTriad.cachedGameState.blueDeck,
                            ScreenMemory.gameState != null ? ScreenMemory.gameState.board : null,
                            ETriadCardOwner.Blue);
                    }
                }
                
                // 確保牌組已正確初始化（特別是在第一次調用時，OnNewScan 可能還沒有被調用）
                // 這解決了在 Game.Reset 之後，FindNextMove 被調用但 deckRed.availableCardMask=0 的問題
                // 傳遞 numCardsPlaced 以便動態調整 unknownCardPool 的位數
                int numCardsPlacedForEnsure = 0;
                if (ScreenMemory.gameState.board != null)
                {
                    for (int idx = 0; idx < ScreenMemory.gameState.board.Length; idx++)
                    {
                        if (ScreenMemory.gameState.board[idx] != null)
                        {
                            numCardsPlacedForEnsure++;
                        }
                    }
                }
                ScreenMemory.EnsureDecksInitialized(MainWindow.GameModel.Npc, isPlayerRed, numCardsPlacedForEnsure);
                
                // 在調用 FindNextMove 之前，確保 gameState 中的 deckRed 和 deckBlue 已經更新
                ScreenMemory.gameState.deckRed = ScreenMemory.deckRed;
                ScreenMemory.gameState.deckBlue = ScreenMemory.deckBlue;
                
                // 檢查 availableCardMask 是否為 0，如果是則記錄警告
                if (isPlayerRed && ScreenMemory.deckRed.availableCardMask == 0)
                {
                    Logger.WriteLine("  WARNING: Before FindNextMove: deckRed.availableCardMask=0x{0:X8}, deckRed.deck={1}, unknownCardPool.Count={2}", 
                        ScreenMemory.deckRed.availableCardMask, 
                        ScreenMemory.deckRed.deck != null ? "not null" : "null",
                        ScreenMemory.deckRed.deck?.unknownCardPool?.Count ?? 0);
                }
                else if (!isPlayerRed && ScreenMemory.deckBlue.availableCardMask == 0)
                {
                    Logger.WriteLine("  WARNING: Before FindNextMove: deckBlue.availableCardMask=0x{0:X8}, deckBlue.deck={1}, unknownCardPool.Count={2}", 
                        ScreenMemory.deckBlue.availableCardMask, 
                        ScreenMemory.deckBlue.deck != null ? "not null" : "null",
                        ScreenMemory.deckBlue.deck?.unknownCardPool?.Count ?? 0);
                }
                
                if (updateFlags != TriadGameScreenMemory.EUpdateFlags.None)
                {
                    // 清除舊的建議，準備設置新的建議
                    MarkerBoard = null;
                    MarkerDeck = null;
                    lastSuggestedBoardPos = -1;
                    lastSuggestedCardIdx = -1;
                    
                    // 更新 lastNumCardsPlaced
                    int currentNumCardsPlaced = 0;
                    for (int idx = 0; idx < ScreenMemory.gameState.board.Length; idx++)
                    {
                        if (ScreenMemory.gameState.board[idx] != null)
                        {
                            currentNumCardsPlaced++;
                        }
                    }
                    lastNumCardsPlaced = currentNumCardsPlaced;
                    
                    // 根據選擇的玩家來計算對應的下一步
                    ETriadGameState originalState = ScreenMemory.gameState.state;
                    ETriadCardOwner playerOwner = isPlayerRed ? ETriadCardOwner.Red : ETriadCardOwner.Blue;
                    ETriadGameState targetState = isPlayerRed ? ETriadGameState.InProgressRed : ETriadGameState.InProgressBlue;
                    
                    // 臨時修改遊戲狀態以計算對應玩家的下一步
                    ScreenMemory.gameState.state = targetState;
                    
                    // 已移除詳細的 Before FindNextMove 日誌以減少 log 文件大小
                    ScreenMemory.gameSolver.FindNextMove(ScreenMemory.gameState, out int solverCardIdx, out int solverBoardPos, out var bestChance);
                    
                    // 已移除詳細的 After FindNextMove 日誌以減少 log 文件大小

                    // 恢復原始狀態（OnNewScan 總是將 state 設置為 InProgressBlue）
                    ScreenMemory.gameState.state = originalState;

                    // 調試：檢查求解器返回的值和 availableCardMask
                    var playerDeck = isPlayerRed ? ScreenMemory.deckRed : ScreenMemory.deckBlue;
                    int currentAvailableCardMask = playerDeck != null ? playerDeck.availableCardMask : 0;
                    Logger.WriteLine("  Solver result: cardIdx={0}, boardPos={1}, winChance={2:P2}, drawChance={3:P2}, expectedResult={4}, availableCardMask=0x{5:X8}",
                        solverCardIdx, solverBoardPos, bestChance.winChance, bestChance.drawChance, bestChance.expectedResult, currentAvailableCardMask);

                    // 根據選擇的玩家使用對應的牌組
                    var solverTriadCard = playerDeck.GetCard(solverCardIdx);
                    
                    // 處理強制卡牌（僅對藍方有效，因為掃描器只掃描藍方的強制卡牌）
                    if (!isPlayerRed && (ScreenMemory.gameState.forcedCardIdx >= 0) && (solverCardIdx != ScreenMemory.gameState.forcedCardIdx))
                    {
                        // swap + chaos may cause selecting wrong instance of duplicated card?
                        // it really, really shouldn't unless solver's agent is broken

                        var forcedCardOb = ScreenMemory.deckBlue.GetCard(ScreenMemory.gameState.forcedCardIdx);

                        var solverCardDesc = solverTriadCard != null ? solverTriadCard.Name.GetCodeName() : "??";
                        var forcedCardDesc = forcedCardOb != null ? forcedCardOb.Name.GetCodeName() : "??";
                        Logger.WriteLine($"Solver selected card [{solverCardIdx}]:{solverCardDesc}, but game wants: [{ScreenMemory.gameState.forcedCardIdx}]:{forcedCardDesc} !");

                        solverCardIdx = ScreenMemory.gameState.forcedCardIdx;
                        solverTriadCard = forcedCardOb;
                    }

                    int playerCardIdx = solverCardIdx;
                    int boardCardIdx = solverBoardPos; // 直接使用 solverBoardPos，不需要檢查 solverCardIdx

                    // 驗證建議的位置是否仍然可用
                    bool isBoardPosAvailable = (boardCardIdx >= 0 && boardCardIdx < ScreenMemory.gameState.board.Length && 
                        ScreenMemory.gameState.board[boardCardIdx] == null);
                    
                    // 驗證建議的卡牌是否仍然可用
                    // 注意：playerCardIdx 可能指向 visible cards (0-4) 或 unknownCardPool (5+)
                    // 所以不能只檢查 playerCardIdx < cards.Length，而應該檢查 availableCardMask
                    bool isCardAvailable = false;
                    if (isPlayerRed)
                    {
                        // 檢查紅方卡牌是否可用
                        var redDeck = ScreenMemory.deckRed;
                        if (redDeck != null && playerCardIdx >= 0 && playerCardIdx < TriadDeckInstance.maxAvailableCards)
                        {
                            isCardAvailable = (redDeck.availableCardMask & (1 << playerCardIdx)) != 0;
                        }
                    }
                    else
                    {
                        // 檢查藍方卡牌是否可用
                        var blueDeck = ScreenMemory.deckBlue;
                        if (blueDeck != null && playerCardIdx >= 0 && playerCardIdx < TriadDeckInstance.maxAvailableCards)
                        {
                            isCardAvailable = (blueDeck.availableCardMask & (1 << playerCardIdx)) != 0;
                        }
                    }

                    Logger.WriteLine("  suggested move: boardPos=[{0}], cardIdx=[{1}], {2} {3} (expected: {4}, win: {5:P2}), boardAvailable={6}, cardAvailable={7}, availableCardMask=0x{8:X8}",
                        boardCardIdx, playerCardIdx, playerOwner,
                        solverTriadCard != null ? solverTriadCard.Name.GetCodeName() : "??",
                        bestChance.expectedResult, bestChance.winChance, isBoardPosAvailable, isCardAvailable, currentAvailableCardMask);

                    // 如果建議的卡牌不可用，記錄詳細信息並跳過設置建議
                    if (!isCardAvailable)
                    {
                        // 檢查這張卡牌是否在牌桌上
                        bool isCardOnBoard = false;
                        if (ScreenMemory.gameState.board != null)
                        {
                            var suggestedCard = playerDeck.GetCard(playerCardIdx);
                            if (suggestedCard != null)
                            {
                                for (int boardIdx = 0; boardIdx < ScreenMemory.gameState.board.Length; boardIdx++)
                                {
                                    if (ScreenMemory.gameState.board[boardIdx] != null &&
                                        ScreenMemory.gameState.board[boardIdx].card == suggestedCard &&
                                        ScreenMemory.gameState.board[boardIdx].owner == playerOwner)
                                    {
                                        isCardOnBoard = true;
                                        Logger.WriteLine("  ERROR: Solver suggested card [{0}] ({1}) which is already on board at position [{2}]! availableCardMask=0x{3:X8}, cardMask=0x{4:X8}. Skipping suggestion.",
                                            playerCardIdx, suggestedCard.Name.GetCodeName(), boardIdx, currentAvailableCardMask, (1 << playerCardIdx));
                                        break;
                                    }
                                }
                            }
                        }
                        
                        if (!isCardOnBoard)
                        {
                            Logger.WriteLine("  ERROR: Solver suggested card [{0}] which is NOT available (not in availableCardMask)! availableCardMask=0x{1:X8}, cardMask=0x{2:X8}. Skipping suggestion.",
                                playerCardIdx, currentAvailableCardMask, (1 << playerCardIdx));
                        }
                        
                        MarkerBoard = null;
                        MarkerDeck = null;
                        lastSuggestedBoardPos = -1;
                        lastSuggestedCardIdx = -1;
                        
                        // 當建議的卡牌不可用時，強制重新計算新的建議
                        // 這確保即使 solver 返回了不可用的卡牌，我們也會嘗試找到新的建議
                        ETriadGameState recalcOriginalState = ScreenMemory.gameState.state;
                        ETriadCardOwner recalcPlayerOwner = isPlayerRed ? ETriadCardOwner.Red : ETriadCardOwner.Blue;
                        ETriadGameState recalcTargetState = isPlayerRed ? ETriadGameState.InProgressRed : ETriadGameState.InProgressBlue;
                        
                        ScreenMemory.gameState.state = recalcTargetState;
                        ScreenMemory.gameSolver.FindNextMove(ScreenMemory.gameState, out int newSolverCardIdx2, out int newSolverBoardPos2, out var newBestChance2);
                        ScreenMemory.gameState.state = recalcOriginalState;
                        
                        // 使用新的建議
                        var newPlayerDeck2 = isPlayerRed ? ScreenMemory.deckRed : ScreenMemory.deckBlue;
                        var newSolverTriadCard2 = newPlayerDeck2.GetCard(newSolverCardIdx2);
                        
                        int newPlayerCardIdx2 = newSolverCardIdx2;
                        int newBoardCardIdx2 = newSolverBoardPos2;
                        
                        bool newIsBoardPosAvailable2 = (newBoardCardIdx2 >= 0 && newBoardCardIdx2 < ScreenMemory.gameState.board.Length && 
                            ScreenMemory.gameState.board[newBoardCardIdx2] == null);
                        
                        bool newIsCardAvailable2 = false;
                        if (isPlayerRed)
                        {
                            var redDeck = ScreenMemory.deckRed;
                            if (redDeck != null && newPlayerCardIdx2 >= 0 && newPlayerCardIdx2 < TriadDeckInstance.maxAvailableCards)
                            {
                                newIsCardAvailable2 = (redDeck.availableCardMask & (1 << newPlayerCardIdx2)) != 0;
                            }
                        }
                        else
                        {
                            var blueDeck = ScreenMemory.deckBlue;
                            if (blueDeck != null && newPlayerCardIdx2 >= 0 && newPlayerCardIdx2 < TriadDeckInstance.maxAvailableCards)
                            {
                                newIsCardAvailable2 = (blueDeck.availableCardMask & (1 << newPlayerCardIdx2)) != 0;
                            }
                        }
                        
                        // 檢查新建議的卡牌是否在牌桌上
                        bool newIsCardOnBoard2 = false;
                        if (ScreenMemory.gameState.board != null && newPlayerCardIdx2 >= 0)
                        {
                            var newSuggestedCard2 = newPlayerDeck2.GetCard(newPlayerCardIdx2);
                            if (newSuggestedCard2 != null)
                            {
                                for (int boardIdx = 0; boardIdx < ScreenMemory.gameState.board.Length; boardIdx++)
                                {
                                    if (ScreenMemory.gameState.board[boardIdx] != null &&
                                        ScreenMemory.gameState.board[boardIdx].card == newSuggestedCard2 &&
                                        ScreenMemory.gameState.board[boardIdx].owner == recalcPlayerOwner)
                                    {
                                        newIsCardOnBoard2 = true;
                                        break;
                                    }
                                }
                            }
                        }
                        
                        if (newIsCardOnBoard2)
                        {
                            newIsCardAvailable2 = false; // 卡牌在牌桌上，標記為不可用
                        }
                        
                        if (newPlayerCardIdx2 >= 0 && newBoardCardIdx2 >= 0 && newIsBoardPosAvailable2 && newIsCardAvailable2 && !newIsCardOnBoard2)
                        {
                            try
                            {
                                // 設置新的建議標記（與上面的邏輯相同）
                                ScreenCardVM newMarkerDeck2 = null;
                                if (newPlayerCardIdx2 < 5)
                                {
                                    Rectangle rectDeckPos2 = isPlayerRed 
                                        ? ScreenAnalyzer.scannerTriad.GetRedCardBox(newPlayerCardIdx2)
                                        : ScreenAnalyzer.scannerTriad.GetBlueCardBox(newPlayerCardIdx2);
                                    newMarkerDeck2 = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                                    AssignGameBoundsToMarker(newMarkerDeck2, rectDeckPos2);
                                }
                                else
                                {
                                    try
                                    {
                                        Rectangle rectDeckPos2 = isPlayerRed 
                                            ? ScreenAnalyzer.scannerTriad.GetRedCardBox(0)
                                            : ScreenAnalyzer.scannerTriad.GetBlueCardBox(0);
                                        newMarkerDeck2 = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                                        AssignGameBoundsToMarker(newMarkerDeck2, rectDeckPos2);
                                        Logger.WriteLine("  NOTE: Card from unknownCardPool (cardIdx={0}), using generic card position for marker", newPlayerCardIdx2);
                                    }
                                    catch (Exception ex)
                                    {
                                        Logger.WriteLine("  WARNING: Cannot show card marker for unknownCardPool card (cardIdx={0}): {1}", newPlayerCardIdx2, ex.Message);
                                    }
                                }

                                Rectangle rectBoardPos2 = ScreenAnalyzer.scannerTriad.GetBoardCardBox(newBoardCardIdx2);
                                var newMarkerBoard2 = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                                AssignGameBoundsToMarker(newMarkerBoard2, rectBoardPos2);

                                if (isPlayerRed)
                                {
                                    newMarkerBoard2.Result = ScreenCardVM.SolverResult.Lose;
                                    if (newMarkerDeck2 != null)
                                    {
                                        newMarkerDeck2.Result = ScreenCardVM.SolverResult.Lose;
                                    }
                                }
                                else
                                {
                                    newMarkerBoard2.Result = ScreenCardVM.SolverResult.Draw;
                                    if (newMarkerDeck2 != null)
                                    {
                                        newMarkerDeck2.Result = ScreenCardVM.SolverResult.Draw;
                                    }
                                }

                                MarkerBoard = newMarkerBoard2;
                                MarkerDeck = newMarkerDeck2;
                                
                                lastSuggestedBoardPos = newBoardCardIdx2;
                                lastSuggestedCardIdx = newPlayerCardIdx2;
                                
                                Logger.WriteLine("  Recalculated suggestion after skipping invalid card: boardPos=[{0}], cardIdx=[{1}], {2} {3} (expected: {4}, win: {5:P2})",
                                    newBoardCardIdx2, newPlayerCardIdx2, recalcPlayerOwner,
                                    newSolverTriadCard2 != null ? newSolverTriadCard2.Name.GetCodeName() : "??",
                                    newBestChance2.expectedResult, newBestChance2.winChance);
                            }
                            catch (Exception ex)
                            {
                                Logger.WriteLine("  ERROR: Exception while setting recalculated suggestion after skipping invalid card: {0}", ex.Message);
                            }
                        }
                        else
                        {
                            Logger.WriteLine("  WARNING: Recalculated suggestion after skipping invalid card is still not available: boardPos=[{0}], cardIdx=[{1}], boardAvailable={2}, cardAvailable={3}, isCardOnBoard={4}",
                                newBoardCardIdx2, newPlayerCardIdx2, newIsBoardPosAvailable2, newIsCardAvailable2, newIsCardOnBoard2);
                        }
                    }
                    else if (playerCardIdx >= 0 && boardCardIdx >= 0 && isBoardPosAvailable && isCardAvailable)
                    {
                        try
                        {
                            // 檢查 cardIdx 是否在可見卡牌範圍內（0-4）
                            // 如果 cardIdx >= 5，說明是 unknownCardPool 中的卡牌，使用第一個可見卡牌位置作為通用標記
                            ScreenCardVM newMarkerDeck = null;
                            if (playerCardIdx < 5)
                            {
                                // 可見卡牌，使用確切位置
                                Rectangle rectDeckPos = isPlayerRed 
                                    ? ScreenAnalyzer.scannerTriad.GetRedCardBox(playerCardIdx)
                                    : ScreenAnalyzer.scannerTriad.GetBlueCardBox(playerCardIdx);
                                newMarkerDeck = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                                AssignGameBoundsToMarker(newMarkerDeck, rectDeckPos);
                            }
                            else
                            {
                                // unknownCardPool 中的卡牌，使用第一個可見卡牌位置作為通用標記
                                // 這樣用戶至少可以看到有一個建議，即使位置不準確
                                try
                                {
                                    Rectangle rectDeckPos = isPlayerRed 
                                        ? ScreenAnalyzer.scannerTriad.GetRedCardBox(0)
                                        : ScreenAnalyzer.scannerTriad.GetBlueCardBox(0);
                                    newMarkerDeck = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                                    AssignGameBoundsToMarker(newMarkerDeck, rectDeckPos);
                                    Logger.WriteLine("  NOTE: Card from unknownCardPool (cardIdx={0}), using generic card position for marker", playerCardIdx);
                                }
                                catch (Exception ex)
                                {
                                    Logger.WriteLine("  WARNING: Cannot show card marker for unknownCardPool card (cardIdx={0}): {1}", playerCardIdx, ex.Message);
                                }
                            }

                            Rectangle rectBoardPos = ScreenAnalyzer.scannerTriad.GetBoardCardBox(boardCardIdx);
                            var newMarkerBoard = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                            AssignGameBoundsToMarker(newMarkerBoard, rectBoardPos);

                            // 根據選擇的玩家來設置標記顏色
                            // 藍方：黃色（Draw），紅方：紅色（Lose）
                            // 這樣可以清楚區分是哪個玩家的建議
                            if (isPlayerRed)
                            {
                                // 紅方玩家：使用紅色標記
                                newMarkerBoard.Result = ScreenCardVM.SolverResult.Lose; // 紅色
                                if (newMarkerDeck != null)
                                {
                                    newMarkerDeck.Result = ScreenCardVM.SolverResult.Lose; // 紅色
                                }
                            }
                            else
                            {
                                // 藍方玩家：使用黃色標記
                                newMarkerBoard.Result = ScreenCardVM.SolverResult.Draw; // 黃色
                                if (newMarkerDeck != null)
                                {
                                    newMarkerDeck.Result = ScreenCardVM.SolverResult.Draw; // 黃色
                                }
                            }

                            MarkerBoard = newMarkerBoard;
                            MarkerDeck = newMarkerDeck; // 如果為 null，則不顯示卡牌標記
                            
                            // 保存建議的位置和卡牌索引，以便後續驗證
                            lastSuggestedBoardPos = boardCardIdx;
                            lastSuggestedCardIdx = playerCardIdx;
                        }
                        catch (Exception) { }
                    }
                    else
                    {
                        // 建議的位置或卡牌已經不可用，清除建議並重新計算
                        lastSuggestedBoardPos = -1;
                        lastSuggestedCardIdx = -1;
                        if (!isBoardPosAvailable)
                        {
                            Logger.WriteLine("  WARNING: Suggested board position [{0}] is already occupied, clearing suggestion and recalculating", boardCardIdx);
                        }
                        if (!isCardAvailable)
                        {
                            Logger.WriteLine("  WARNING: Suggested card [{0}] is no longer available, clearing suggestion and recalculating", playerCardIdx);
                        }
                        MarkerBoard = null;
                        MarkerDeck = null;
                        lastSuggestedBoardPos = -1;
                        lastSuggestedCardIdx = -1;
                        
                        // 強制重新計算（即使 updateFlags == None）
                        // 這確保當建議不可用時，我們會嘗試找到新的建議
                        ETriadGameState recalcOriginalState = ScreenMemory.gameState.state;
                        ETriadCardOwner recalcPlayerOwner = isPlayerRed ? ETriadCardOwner.Red : ETriadCardOwner.Blue;
                        ETriadGameState recalcTargetState = isPlayerRed ? ETriadGameState.InProgressRed : ETriadGameState.InProgressBlue;
                        
                        ScreenMemory.gameState.state = recalcTargetState;
                        ScreenMemory.gameSolver.FindNextMove(ScreenMemory.gameState, out int newSolverCardIdx, out int newSolverBoardPos, out var newBestChance);
                        ScreenMemory.gameState.state = recalcOriginalState;
                        
                        // 使用新的建議
                        var newPlayerDeck = isPlayerRed ? ScreenMemory.deckRed : ScreenMemory.deckBlue;
                        var newSolverTriadCard = newPlayerDeck.GetCard(newSolverCardIdx);
                        
                        int newPlayerCardIdx = newSolverCardIdx;
                        int newBoardCardIdx = newSolverBoardPos;
                        
                        bool newIsBoardPosAvailable = (newBoardCardIdx >= 0 && newBoardCardIdx < ScreenMemory.gameState.board.Length && 
                            ScreenMemory.gameState.board[newBoardCardIdx] == null);
                        
                        // 注意：newPlayerCardIdx 可能指向 visible cards (0-4) 或 unknownCardPool (5+)
                        // 所以不能只檢查 newPlayerCardIdx < cards.Length，而應該檢查 availableCardMask
                        bool newIsCardAvailable = false;
                        if (isPlayerRed)
                        {
                            var redDeck = ScreenMemory.deckRed;
                            if (redDeck != null && newPlayerCardIdx >= 0 && newPlayerCardIdx < TriadDeckInstance.maxAvailableCards)
                            {
                                newIsCardAvailable = (redDeck.availableCardMask & (1 << newPlayerCardIdx)) != 0;
                            }
                        }
                        else
                        {
                            var blueDeck = ScreenMemory.deckBlue;
                            if (blueDeck != null && newPlayerCardIdx >= 0 && newPlayerCardIdx < TriadDeckInstance.maxAvailableCards)
                            {
                                newIsCardAvailable = (blueDeck.availableCardMask & (1 << newPlayerCardIdx)) != 0;
                            }
                        }
                        
                        if (newPlayerCardIdx >= 0 && newBoardCardIdx >= 0 && newIsBoardPosAvailable && newIsCardAvailable)
                        {
                            try
                            {
                                // 檢查 cardIdx 是否在可見卡牌範圍內（0-4）
                                // 如果 cardIdx >= 5，說明是 unknownCardPool 中的卡牌，使用第一個可見卡牌位置作為通用標記
                                ScreenCardVM newMarkerDeck = null;
                                if (newPlayerCardIdx < 5)
                                {
                                    // 可見卡牌，使用確切位置
                                    Rectangle rectDeckPos = isPlayerRed 
                                        ? ScreenAnalyzer.scannerTriad.GetRedCardBox(newPlayerCardIdx)
                                        : ScreenAnalyzer.scannerTriad.GetBlueCardBox(newPlayerCardIdx);
                                    newMarkerDeck = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                                    AssignGameBoundsToMarker(newMarkerDeck, rectDeckPos);
                                }
                                else
                                {
                                    // unknownCardPool 中的卡牌，使用第一個可見卡牌位置作為通用標記
                                    try
                                    {
                                        Rectangle rectDeckPos = isPlayerRed 
                                            ? ScreenAnalyzer.scannerTriad.GetRedCardBox(0)
                                            : ScreenAnalyzer.scannerTriad.GetBlueCardBox(0);
                                        newMarkerDeck = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                                        AssignGameBoundsToMarker(newMarkerDeck, rectDeckPos);
                                        Logger.WriteLine("  NOTE: Card from unknownCardPool (cardIdx={0}), using generic card position for marker", newPlayerCardIdx);
                                    }
                                    catch (Exception ex)
                                    {
                                        Logger.WriteLine("  WARNING: Cannot show card marker for unknownCardPool card (cardIdx={0}): {1}", newPlayerCardIdx, ex.Message);
                                    }
                                }

                                Rectangle rectBoardPos = ScreenAnalyzer.scannerTriad.GetBoardCardBox(newBoardCardIdx);
                                var newMarkerBoard = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                                AssignGameBoundsToMarker(newMarkerBoard, rectBoardPos);

                                if (isPlayerRed)
                                {
                                    newMarkerBoard.Result = ScreenCardVM.SolverResult.Lose;
                                    if (newMarkerDeck != null)
                                    {
                                        newMarkerDeck.Result = ScreenCardVM.SolverResult.Lose;
                                    }
                                }
                                else
                                {
                                    newMarkerBoard.Result = ScreenCardVM.SolverResult.Draw;
                                    if (newMarkerDeck != null)
                                    {
                                        newMarkerDeck.Result = ScreenCardVM.SolverResult.Draw;
                                    }
                                }

                                MarkerBoard = newMarkerBoard;
                                MarkerDeck = newMarkerDeck; // 如果為 null，則不顯示卡牌標記
                                
                                // 保存新的建議位置和卡牌索引
                                lastSuggestedBoardPos = newBoardCardIdx;
                                lastSuggestedCardIdx = newPlayerCardIdx;
                                
                                Logger.WriteLine("  Recalculated suggestion: boardPos=[{0}], cardIdx=[{1}], {2} {3} (expected: {4}, win: {5:P2})",
                                    newBoardCardIdx, newPlayerCardIdx, recalcPlayerOwner,
                                    newSolverTriadCard != null ? newSolverTriadCard.Name.GetCodeName() : "??",
                                    newBestChance.expectedResult, newBestChance.winChance);
                            }
                            catch (Exception) { }
                        }
                        else
                        {
                            // 重新計算後，新的建議仍然不可用，記錄詳細信息以便調試
                            Logger.WriteLine("  WARNING: Recalculated suggestion is still not available: boardPos=[{0}], cardIdx=[{1}], boardAvailable={2}, cardAvailable={3}, availableCardMask=0x{4:X8}",
                                newBoardCardIdx, newPlayerCardIdx, newIsBoardPosAvailable, newIsCardAvailable,
                                isPlayerRed ? (ScreenMemory.deckRed?.availableCardMask ?? 0) : (ScreenMemory.deckBlue?.availableCardMask ?? 0));
                            lastSuggestedBoardPos = -1;
                            lastSuggestedCardIdx = -1;
                        }
                    }
                }
                else
                {
                    // 驗證現有的建議是否仍然有效
                    // 首先檢查牌桌是否有變化（numCardsPlaced 增加），如果有變化，強制重新計算
                    // 注意：即使 OnNewScan 返回 skip，gameState.board 仍然會被更新
                    // 但為了確保準確性，我們也檢查 cachedGameState.board
                    int currentNumCardsPlaced = 0;
                    int currentNumCardsPlacedFromCached = 0;
                    
                    // 從 gameState.board 計算
                    for (int idx = 0; idx < ScreenMemory.gameState.board.Length; idx++)
                    {
                        if (ScreenMemory.gameState.board[idx] != null)
                        {
                            currentNumCardsPlaced++;
                        }
                    }
                    
                    // 從 cachedGameState.board 計算（更準確，因為它是最新的掃描結果）
                    if (ScreenAnalyzer.scannerTriad.cachedGameState != null)
                    {
                        for (int idx = 0; idx < ScreenAnalyzer.scannerTriad.cachedGameState.board.Length; idx++)
                        {
                            if (ScreenAnalyzer.scannerTriad.cachedGameState.board[idx] != null)
                            {
                                currentNumCardsPlacedFromCached++;
                            }
                        }
                    }
                    
                    // 使用較大的值（因為 cachedGameState 可能比 gameState 更新）
                    int actualNumCardsPlaced = Math.Max(currentNumCardsPlaced, currentNumCardsPlacedFromCached);
                    
                    // 調試：記錄檢測到的牌桌狀態
                    if (markerBoard != null)
                    {
                        Logger.WriteLine("  DEBUG: Checking board change: lastNumCardsPlaced={0}, currentNumCardsPlaced={1}, currentNumCardsPlacedFromCached={2}, actualNumCardsPlaced={3}", 
                            lastNumCardsPlaced, currentNumCardsPlaced, currentNumCardsPlacedFromCached, actualNumCardsPlaced);
                    }
                    
                    // 如果 lastNumCardsPlaced < 0，說明是第一次，應該初始化它
                    if (lastNumCardsPlaced < 0)
                    {
                        lastNumCardsPlaced = actualNumCardsPlaced;
                        if (markerBoard != null)
                        {
                            Logger.WriteLine("  DEBUG: Initialized lastNumCardsPlaced={0}", lastNumCardsPlaced);
                        }
                    }
                    
                    // 首先檢查當前建議的位置和卡牌是否仍然可用（無論 numCardsPlaced 是否變化）
                    // 這確保即使 numCardsPlaced 沒有變化，如果建議的位置被佔用或卡牌已被使用，也會重新計算
                    bool shouldRecalculate = false;
                    if (markerBoard != null && lastSuggestedBoardPos >= 0 && lastSuggestedCardIdx >= 0)
                    {
                        bool isCurrentBoardPosAvailable = (lastSuggestedBoardPos < ScreenMemory.gameState.board.Length && 
                            ScreenMemory.gameState.board[lastSuggestedBoardPos] == null);
                        
                        bool isCurrentCardAvailable = false;
                        if (isPlayerRed)
                        {
                            var redDeck = ScreenMemory.deckRed;
                            if (redDeck != null && lastSuggestedCardIdx >= 0 && lastSuggestedCardIdx < TriadDeckInstance.maxAvailableCards)
                            {
                                isCurrentCardAvailable = (redDeck.availableCardMask & (1 << lastSuggestedCardIdx)) != 0;
                            }
                        }
                        else
                        {
                            var blueDeck = ScreenMemory.deckBlue;
                            if (blueDeck != null && lastSuggestedCardIdx >= 0 && lastSuggestedCardIdx < TriadDeckInstance.maxAvailableCards)
                            {
                                isCurrentCardAvailable = (blueDeck.availableCardMask & (1 << lastSuggestedCardIdx)) != 0;
                            }
                        }
                        
                        if (!isCurrentBoardPosAvailable)
                        {
                            Logger.WriteLine("  INFO: Current suggestion at board position [{0}] is now occupied, clearing suggestion and recalculating", lastSuggestedBoardPos);
                            shouldRecalculate = true;
                        }
                        else if (!isCurrentCardAvailable)
                        {
                            Logger.WriteLine("  INFO: Current suggestion card [{0}] is no longer available (already placed), clearing suggestion and recalculating", lastSuggestedCardIdx);
                            shouldRecalculate = true;
                        }
                    }
                    
                    // 如果牌桌上有新卡牌被放置，強制清除建議並重新計算
                    if (markerBoard != null && actualNumCardsPlaced > lastNumCardsPlaced)
                    {
                        Logger.WriteLine("  INFO: Board changed (numCardsPlaced: {0} -> {1}), clearing suggestion and recalculating", lastNumCardsPlaced, actualNumCardsPlaced);
                        shouldRecalculate = true;
                    }
                    
                    if (shouldRecalculate)
                    {
                        MarkerBoard = null;
                        MarkerDeck = null;
                        lastSuggestedBoardPos = -1;
                        lastSuggestedCardIdx = -1;
                        lastNumCardsPlaced = actualNumCardsPlaced;
                        
                        // 強制重新計算
                        ETriadGameState recalcOriginalState2 = ScreenMemory.gameState.state;
                        ETriadCardOwner recalcPlayerOwner2 = isPlayerRed ? ETriadCardOwner.Red : ETriadCardOwner.Blue;
                        ETriadGameState recalcTargetState2 = isPlayerRed ? ETriadGameState.InProgressRed : ETriadGameState.InProgressBlue;
                        
                        ScreenMemory.gameState.state = recalcTargetState2;
                        bool hasMove = ScreenMemory.gameSolver.FindNextMove(ScreenMemory.gameState, out int newSolverCardIdx, out int newSolverBoardPos, out var newBestChance);
                        ScreenMemory.gameState.state = recalcOriginalState2;
                        
                        Logger.WriteLine("  DEBUG: Recalculation result: hasMove={0}, cardIdx={1}, boardPos={2}, winChance={3:P2}", 
                            hasMove, newSolverCardIdx, newSolverBoardPos, newBestChance.winChance);
                        
                        // 使用新的建議（與上面的邏輯相同）
                        var newPlayerDeck = isPlayerRed ? ScreenMemory.deckRed : ScreenMemory.deckBlue;
                        var newSolverTriadCard = newPlayerDeck.GetCard(newSolverCardIdx);
                        
                        int newPlayerCardIdx = newSolverCardIdx;
                        int newBoardCardIdx = newSolverBoardPos;
                        
                        bool newIsBoardPosAvailable = (newBoardCardIdx >= 0 && newBoardCardIdx < ScreenMemory.gameState.board.Length && 
                            ScreenMemory.gameState.board[newBoardCardIdx] == null);
                        
                        // 注意：newPlayerCardIdx 可能指向 visible cards (0-4) 或 unknownCardPool (5+)
                        // 所以不能只檢查 newPlayerCardIdx < cards.Length，而應該檢查 availableCardMask
                        bool newIsCardAvailable = false;
                        if (isPlayerRed)
                        {
                            var redDeck = ScreenMemory.deckRed;
                            if (redDeck != null && newPlayerCardIdx >= 0 && newPlayerCardIdx < TriadDeckInstance.maxAvailableCards)
                            {
                                newIsCardAvailable = (redDeck.availableCardMask & (1 << newPlayerCardIdx)) != 0;
                            }
                        }
                        else
                        {
                            var blueDeck = ScreenMemory.deckBlue;
                            if (blueDeck != null && newPlayerCardIdx >= 0 && newPlayerCardIdx < TriadDeckInstance.maxAvailableCards)
                            {
                                newIsCardAvailable = (blueDeck.availableCardMask & (1 << newPlayerCardIdx)) != 0;
                            }
                        }
                        
                        if (hasMove && newPlayerCardIdx >= 0 && newBoardCardIdx >= 0 && newIsBoardPosAvailable && newIsCardAvailable)
                        {
                            try
                            {
                                // 檢查 cardIdx 是否在可見卡牌範圍內（0-4）
                                // 如果 cardIdx >= 5，說明是 unknownCardPool 中的卡牌，使用第一個可見卡牌位置作為通用標記
                                ScreenCardVM newMarkerDeck = null;
                                if (newPlayerCardIdx < 5)
                                {
                                    // 可見卡牌，使用確切位置
                                    Rectangle rectDeckPos = isPlayerRed 
                                        ? ScreenAnalyzer.scannerTriad.GetRedCardBox(newPlayerCardIdx)
                                        : ScreenAnalyzer.scannerTriad.GetBlueCardBox(newPlayerCardIdx);
                                    newMarkerDeck = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                                    AssignGameBoundsToMarker(newMarkerDeck, rectDeckPos);
                                }
                                else
                                {
                                    // unknownCardPool 中的卡牌，使用第一個可見卡牌位置作為通用標記
                                    try
                                    {
                                        Rectangle rectDeckPos = isPlayerRed 
                                            ? ScreenAnalyzer.scannerTriad.GetRedCardBox(0)
                                            : ScreenAnalyzer.scannerTriad.GetBlueCardBox(0);
                                        newMarkerDeck = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                                        AssignGameBoundsToMarker(newMarkerDeck, rectDeckPos);
                                        Logger.WriteLine("  NOTE: Card from unknownCardPool (cardIdx={0}), using generic card position for marker", newPlayerCardIdx);
                                    }
                                    catch (Exception ex)
                                    {
                                        Logger.WriteLine("  WARNING: Cannot show card marker for unknownCardPool card (cardIdx={0}): {1}", newPlayerCardIdx, ex.Message);
                                    }
                                }

                                Rectangle rectBoardPos = ScreenAnalyzer.scannerTriad.GetBoardCardBox(newBoardCardIdx);
                                var newMarkerBoard = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                                AssignGameBoundsToMarker(newMarkerBoard, rectBoardPos);

                                if (isPlayerRed)
                                {
                                    newMarkerBoard.Result = ScreenCardVM.SolverResult.Lose;
                                    if (newMarkerDeck != null)
                                    {
                                        newMarkerDeck.Result = ScreenCardVM.SolverResult.Lose;
                                    }
                                }
                                else
                                {
                                    newMarkerBoard.Result = ScreenCardVM.SolverResult.Draw;
                                    if (newMarkerDeck != null)
                                    {
                                        newMarkerDeck.Result = ScreenCardVM.SolverResult.Draw;
                                    }
                                }

                                MarkerBoard = newMarkerBoard;
                                MarkerDeck = newMarkerDeck; // 如果為 null，則不顯示卡牌標記
                                
                                // 保存新的建議位置和卡牌索引
                                lastSuggestedBoardPos = newBoardCardIdx;
                                lastSuggestedCardIdx = newPlayerCardIdx;
                                
                                Logger.WriteLine("  Recalculated suggestion after board change: boardPos=[{0}], cardIdx=[{1}], {2} {3} (expected: {4}, win: {5:P2}), showCardMarker={6}",
                                    newBoardCardIdx, newPlayerCardIdx, recalcPlayerOwner2,
                                    newSolverTriadCard != null ? newSolverTriadCard.Name.GetCodeName() : "??",
                                    newBestChance.expectedResult, newBestChance.winChance, newMarkerDeck != null);
                            }
                            catch (Exception ex)
                            {
                                Logger.WriteLine("  ERROR: Exception while setting recalculated suggestion: {0}", ex.Message);
                            }
                        }
                        else
                        {
                            Logger.WriteLine("  WARNING: Recalculated suggestion after board change is not available: hasMove={0}, boardPos=[{1}], cardIdx=[{2}], boardAvailable={3}, cardAvailable={4}",
                                hasMove, newBoardCardIdx, newPlayerCardIdx, newIsBoardPosAvailable, newIsCardAvailable);
                            lastSuggestedBoardPos = -1;
                            lastSuggestedCardIdx = -1;
                        }
                    }
                    else
                    {
                        if (markerBoard != null)
                        {
                        // 更新 lastNumCardsPlaced（即使没有变化，也要更新以便下次比较）
                        lastNumCardsPlaced = actualNumCardsPlaced;
                        
                        // 首先使用保存的位置索引來檢查（更可靠）
                        int suggestedBoardPos = lastSuggestedBoardPos;
                        
                        // 如果保存的位置索引無效，嘗試通過屏幕座標匹配來找到位置
                        if (suggestedBoardPos < 0 || suggestedBoardPos >= ScreenMemory.gameState.board.Length)
                        {
                            suggestedBoardPos = -1;
                        for (int idx = 0; idx < ScreenMemory.gameState.board.Length; idx++)
                        {
                            try
                            {
                                Rectangle boardCardBox = ScreenAnalyzer.scannerTriad.GetBoardCardBox(idx);
                                // 將 boardCardBox 轉換為屏幕座標
                                Rectangle screenBoardCardBox = ScreenAnalyzer.ConvertGameToScreen(boardCardBox);
                                if (screenBoardCardBox.Width == 0)
                                {
                                    screenBoardCardBox = new Rectangle(boardCardBox.Location, boardCardBox.Size);
                                }
                                
                                // 從 MarkerBoard 構建 Rectangle
                                Rectangle markerBounds = new Rectangle(markerBoard.ScreenCoords, markerBoard.ScreenSize);
                                
                                // 檢查 MarkerBoard 的屏幕座標是否與這個位置匹配
                                // 使用一個小的容差範圍來匹配（因為屏幕座標可能有輕微偏差）
                                int tolerance = 10; // 10像素的容差
                                if (Math.Abs(markerBounds.X - screenBoardCardBox.X) < tolerance &&
                                    Math.Abs(markerBounds.Y - screenBoardCardBox.Y) < tolerance &&
                                    Math.Abs(markerBounds.Width - screenBoardCardBox.Width) < tolerance &&
                                    Math.Abs(markerBounds.Height - screenBoardCardBox.Height) < tolerance)
                                {
                                    suggestedBoardPos = idx;
                                    break;
                                }
                            }
                            catch (Exception) { }
                        }
                        }
                        
                        // 如果找到了對應的位置（無論是通過保存的索引還是屏幕座標匹配），檢查該位置是否仍然可用
                        if (suggestedBoardPos >= 0)
                        {
                            bool isBoardPosAvailable = (suggestedBoardPos < ScreenMemory.gameState.board.Length && 
                                ScreenMemory.gameState.board[suggestedBoardPos] == null);
                            
                            if (!isBoardPosAvailable)
                            {
                                // 建議的位置已經被佔用，清除建議並重新計算
                                Logger.WriteLine("  WARNING: Existing suggestion at board position [{0}] is now occupied, clearing suggestion and recalculating", suggestedBoardPos);
                                MarkerBoard = null;
                                MarkerDeck = null;
                                lastSuggestedBoardPos = -1;
                                lastSuggestedCardIdx = -1;
                                
                                // 強制重新計算
                                ETriadGameState recalcOriginalState2 = ScreenMemory.gameState.state;
                                ETriadCardOwner recalcPlayerOwner2 = isPlayerRed ? ETriadCardOwner.Red : ETriadCardOwner.Blue;
                                ETriadGameState recalcTargetState2 = isPlayerRed ? ETriadGameState.InProgressRed : ETriadGameState.InProgressBlue;
                                
                                ScreenMemory.gameState.state = recalcTargetState2;
                                ScreenMemory.gameSolver.FindNextMove(ScreenMemory.gameState, out int newSolverCardIdx, out int newSolverBoardPos, out var newBestChance);
                                ScreenMemory.gameState.state = recalcOriginalState2;
                                
                                // 使用新的建議（與上面的邏輯相同）
                                var newPlayerDeck = isPlayerRed ? ScreenMemory.deckRed : ScreenMemory.deckBlue;
                                var newSolverTriadCard = newPlayerDeck.GetCard(newSolverCardIdx);
                                
                                int newPlayerCardIdx = newSolverCardIdx;
                                int newBoardCardIdx = newSolverBoardPos;
                                
                                bool newIsBoardPosAvailable = (newBoardCardIdx >= 0 && newBoardCardIdx < ScreenMemory.gameState.board.Length && 
                                    ScreenMemory.gameState.board[newBoardCardIdx] == null);
                                
                                // 注意：newPlayerCardIdx 可能指向 visible cards (0-4) 或 unknownCardPool (5+)
                                // 所以不能只檢查 newPlayerCardIdx < cards.Length，而應該檢查 availableCardMask
                                bool newIsCardAvailable = false;
                                if (isPlayerRed)
                                {
                                    var redDeck = ScreenMemory.deckRed;
                                    if (redDeck != null && newPlayerCardIdx >= 0 && newPlayerCardIdx < TriadDeckInstance.maxAvailableCards)
                                    {
                                        newIsCardAvailable = (redDeck.availableCardMask & (1 << newPlayerCardIdx)) != 0;
                                    }
                                }
                                else
                                {
                                    var blueDeck = ScreenMemory.deckBlue;
                                    if (blueDeck != null && newPlayerCardIdx >= 0 && newPlayerCardIdx < TriadDeckInstance.maxAvailableCards)
                                    {
                                        newIsCardAvailable = (blueDeck.availableCardMask & (1 << newPlayerCardIdx)) != 0;
                                    }
                                }
                                
                                if (newPlayerCardIdx >= 0 && newBoardCardIdx >= 0 && newIsBoardPosAvailable && newIsCardAvailable)
                                {
                                    try
                                    {
                                        // 檢查 cardIdx 是否在可見卡牌範圍內（0-4）
                                        // 如果 cardIdx >= 5，說明是 unknownCardPool 中的卡牌，使用第一個可見卡牌位置作為通用標記
                                        ScreenCardVM newMarkerDeck = null;
                                        if (newPlayerCardIdx < 5)
                                        {
                                            // 可見卡牌，使用確切位置
                                            Rectangle rectDeckPos = isPlayerRed 
                                                ? ScreenAnalyzer.scannerTriad.GetRedCardBox(newPlayerCardIdx)
                                                : ScreenAnalyzer.scannerTriad.GetBlueCardBox(newPlayerCardIdx);
                                            newMarkerDeck = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                                            AssignGameBoundsToMarker(newMarkerDeck, rectDeckPos);
                                        }
                                        else
                                        {
                                            // unknownCardPool 中的卡牌，使用第一個可見卡牌位置作為通用標記
                                            try
                                            {
                                                Rectangle rectDeckPos = isPlayerRed 
                                                    ? ScreenAnalyzer.scannerTriad.GetRedCardBox(0)
                                                    : ScreenAnalyzer.scannerTriad.GetBlueCardBox(0);
                                                newMarkerDeck = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                                                AssignGameBoundsToMarker(newMarkerDeck, rectDeckPos);
                                                Logger.WriteLine("  NOTE: Card from unknownCardPool (cardIdx={0}), using generic card position for marker", newPlayerCardIdx);
                                            }
                                            catch (Exception ex)
                                            {
                                                Logger.WriteLine("  WARNING: Cannot show card marker for unknownCardPool card (cardIdx={0}): {1}", newPlayerCardIdx, ex.Message);
                                            }
                                        }

                                        Rectangle rectBoardPos = ScreenAnalyzer.scannerTriad.GetBoardCardBox(newBoardCardIdx);
                                        var newMarkerBoard = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                                        AssignGameBoundsToMarker(newMarkerBoard, rectBoardPos);

                                        if (isPlayerRed)
                                        {
                                            newMarkerBoard.Result = ScreenCardVM.SolverResult.Lose;
                                            if (newMarkerDeck != null)
                                            {
                                                newMarkerDeck.Result = ScreenCardVM.SolverResult.Lose;
                                            }
                                        }
                                        else
                                        {
                                            newMarkerBoard.Result = ScreenCardVM.SolverResult.Draw;
                                            if (newMarkerDeck != null)
                                            {
                                                newMarkerDeck.Result = ScreenCardVM.SolverResult.Draw;
                                            }
                                        }

                                        MarkerBoard = newMarkerBoard;
                                        MarkerDeck = newMarkerDeck; // 如果為 null，則不顯示卡牌標記
                                        
                                        // 保存新的建議位置和卡牌索引
                                        lastSuggestedBoardPos = newBoardCardIdx;
                                        lastSuggestedCardIdx = newPlayerCardIdx;
                                        
                                        Logger.WriteLine("  Recalculated suggestion: boardPos=[{0}], cardIdx=[{1}], {2} {3} (expected: {4}, win: {5:P2})",
                                            newBoardCardIdx, newPlayerCardIdx, recalcPlayerOwner2,
                                            newSolverTriadCard != null ? newSolverTriadCard.Name.GetCodeName() : "??",
                                            newBestChance.expectedResult, newBestChance.winChance);
                                    }
                                    catch (Exception) { }
                                }
                                else
                                {
                                    lastSuggestedBoardPos = -1;
                                    lastSuggestedCardIdx = -1;
                                }
                            }
                            else
                            {
                                // refresh markers (位置仍然可用)
                                // 確保保存的位置索引仍然有效
                                if (lastSuggestedBoardPos != suggestedBoardPos)
                                {
                                    lastSuggestedBoardPos = suggestedBoardPos;
                                }
                                var tempBoard = markerBoard;
                                var tempDeck = markerDeck;
                                MarkerBoard = null; MarkerBoard = tempBoard;
                                MarkerDeck = null; MarkerDeck = tempDeck;
                            }
                        }
                        else
                        {
                            // 無法確定對應的位置，保持現有建議（可能是第一次掃描，還沒有建立對應關係）
                            var tempBoard = markerBoard;
                            var tempDeck = markerDeck;
                            MarkerBoard = null; MarkerBoard = tempBoard;
                            MarkerDeck = null; MarkerDeck = tempDeck;
                        }
                        }
                        else
                        {
                            // 沒有現有建議，更新 lastNumCardsPlaced 以便下次比較
                            lastNumCardsPlaced = actualNumCardsPlaced;
                            
                            // 沒有現有建議，即使 updateFlags == None，也應該重新計算建議
                            // 這確保在第一次掃描或建議被清除後，仍然會顯示新的建議
                            
                            // 重新計算建議
                            ETriadGameState recalcOriginalState3 = ScreenMemory.gameState.state;
                            ETriadCardOwner recalcPlayerOwner3 = isPlayerRed ? ETriadCardOwner.Red : ETriadCardOwner.Blue;
                            ETriadGameState recalcTargetState3 = isPlayerRed ? ETriadGameState.InProgressRed : ETriadGameState.InProgressBlue;
                            
                            ScreenMemory.gameState.state = recalcTargetState3;
                            ScreenMemory.gameSolver.FindNextMove(ScreenMemory.gameState, out int newSolverCardIdx3, out int newSolverBoardPos3, out var newBestChance3);
                            ScreenMemory.gameState.state = recalcOriginalState3;
                            
                            // 使用新的建議
                            var newPlayerDeck3 = isPlayerRed ? ScreenMemory.deckRed : ScreenMemory.deckBlue;
                            var newSolverTriadCard3 = newPlayerDeck3.GetCard(newSolverCardIdx3);
                            
                            int newPlayerCardIdx3 = newSolverCardIdx3;
                            int newBoardCardIdx3 = newSolverBoardPos3;
                            
                            bool newIsBoardPosAvailable3 = (newBoardCardIdx3 >= 0 && newBoardCardIdx3 < ScreenMemory.gameState.board.Length && 
                                ScreenMemory.gameState.board[newBoardCardIdx3] == null);
                            
                            bool newIsCardAvailable3 = false;
                            if (isPlayerRed)
                            {
                                var redDeck = ScreenMemory.deckRed;
                                if (redDeck != null && newPlayerCardIdx3 >= 0 && newPlayerCardIdx3 < TriadDeckInstance.maxAvailableCards)
                                {
                                    newIsCardAvailable3 = (redDeck.availableCardMask & (1 << newPlayerCardIdx3)) != 0;
                                }
                            }
                            else
                            {
                                var blueDeck = ScreenMemory.deckBlue;
                                if (blueDeck != null && newPlayerCardIdx3 >= 0 && newPlayerCardIdx3 < TriadDeckInstance.maxAvailableCards)
                                {
                                    newIsCardAvailable3 = (blueDeck.availableCardMask & (1 << newPlayerCardIdx3)) != 0;
                                }
                            }
                            
                            // 檢查新建議的卡牌是否在牌桌上
                            bool newIsCardOnBoard3 = false;
                            if (ScreenMemory.gameState.board != null && newPlayerCardIdx3 >= 0)
                            {
                                var newSuggestedCard3 = newPlayerDeck3.GetCard(newPlayerCardIdx3);
                                if (newSuggestedCard3 != null)
                                {
                                    for (int boardIdx = 0; boardIdx < ScreenMemory.gameState.board.Length; boardIdx++)
                                    {
                                        if (ScreenMemory.gameState.board[boardIdx] != null &&
                                            ScreenMemory.gameState.board[boardIdx].card == newSuggestedCard3 &&
                                            ScreenMemory.gameState.board[boardIdx].owner == recalcPlayerOwner3)
                                        {
                                            newIsCardOnBoard3 = true;
                                            break;
                                        }
                                    }
                                }
                            }
                            
                            if (newIsCardOnBoard3)
                            {
                                newIsCardAvailable3 = false; // 卡牌在牌桌上，標記為不可用
                            }
                            
                            if (newPlayerCardIdx3 >= 0 && newBoardCardIdx3 >= 0 && newIsBoardPosAvailable3 && newIsCardAvailable3 && !newIsCardOnBoard3)
                            {
                                try
                                {
                                    // 檢查 cardIdx 是否在可見卡牌範圍內（0-4）
                                    // 如果 cardIdx >= 5，說明是 unknownCardPool 中的卡牌，使用第一個可見卡牌位置作為通用標記
                                    ScreenCardVM newMarkerDeck3 = null;
                                    if (newPlayerCardIdx3 < 5)
                                    {
                                        // 可見卡牌，使用確切位置
                                        Rectangle rectDeckPos3 = isPlayerRed 
                                            ? ScreenAnalyzer.scannerTriad.GetRedCardBox(newPlayerCardIdx3)
                                            : ScreenAnalyzer.scannerTriad.GetBlueCardBox(newPlayerCardIdx3);
                                        newMarkerDeck3 = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                                        AssignGameBoundsToMarker(newMarkerDeck3, rectDeckPos3);
                                    }
                                    else
                                    {
                                        // unknownCardPool 中的卡牌，使用第一個可見卡牌位置作為通用標記
                                        try
                                        {
                                            Rectangle rectDeckPos3 = isPlayerRed 
                                                ? ScreenAnalyzer.scannerTriad.GetRedCardBox(0)
                                                : ScreenAnalyzer.scannerTriad.GetBlueCardBox(0);
                                            newMarkerDeck3 = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                                            AssignGameBoundsToMarker(newMarkerDeck3, rectDeckPos3);
                                            Logger.WriteLine("  NOTE: Card from unknownCardPool (cardIdx={0}), using generic card position for marker", newPlayerCardIdx3);
                                        }
                                        catch (Exception ex)
                                        {
                                            Logger.WriteLine("  WARNING: Cannot show card marker for unknownCardPool card (cardIdx={0}): {1}", newPlayerCardIdx3, ex.Message);
                                        }
                                    }

                                    Rectangle rectBoardPos3 = ScreenAnalyzer.scannerTriad.GetBoardCardBox(newBoardCardIdx3);
                                    var newMarkerBoard3 = new ScreenCardVM() { DrawMode = ScreenCoordVM.Mode.Default, Duration = settingsDB.markerDurationCard };
                                    AssignGameBoundsToMarker(newMarkerBoard3, rectBoardPos3);

                                    if (isPlayerRed)
                                    {
                                        newMarkerBoard3.Result = ScreenCardVM.SolverResult.Lose;
                                        if (newMarkerDeck3 != null)
                                        {
                                            newMarkerDeck3.Result = ScreenCardVM.SolverResult.Lose;
                                        }
                                    }
                                    else
                                    {
                                        newMarkerBoard3.Result = ScreenCardVM.SolverResult.Draw;
                                        if (newMarkerDeck3 != null)
                                        {
                                            newMarkerDeck3.Result = ScreenCardVM.SolverResult.Draw;
                                        }
                                    }

                                    MarkerBoard = newMarkerBoard3;
                                    MarkerDeck = newMarkerDeck3; // 如果為 null，則不顯示卡牌標記
                                    
                                    // 保存新的建議位置和卡牌索引
                                    lastSuggestedBoardPos = newBoardCardIdx3;
                                    lastSuggestedCardIdx = newPlayerCardIdx3;
                                    
                                    Logger.WriteLine("  Recalculated suggestion (no existing marker): boardPos=[{0}], cardIdx=[{1}], {2} {3} (expected: {4}, win: {5:P2})",
                                        newBoardCardIdx3, newPlayerCardIdx3, recalcPlayerOwner3,
                                        newSolverTriadCard3 != null ? newSolverTriadCard3.Name.GetCodeName() : "??",
                                        newBestChance3.expectedResult, newBestChance3.winChance);
                                }
                                catch (Exception) { }
                            }
                            else
                            {
                                // 重新計算後，新的建議仍然不可用，記錄詳細信息以便調試
                                Logger.WriteLine("  WARNING: Recalculated suggestion (no existing marker) is still not available: boardPos=[{0}], cardIdx=[{1}], boardAvailable={2}, cardAvailable={3}, isCardOnBoard={4}, availableCardMask=0x{5:X8}",
                                    newBoardCardIdx3, newPlayerCardIdx3, newIsBoardPosAvailable3, newIsCardAvailable3, newIsCardOnBoard3,
                                    isPlayerRed ? (ScreenMemory.deckRed?.availableCardMask ?? 0) : (ScreenMemory.deckBlue?.availableCardMask ?? 0));
                                lastSuggestedBoardPos = -1;
                                lastSuggestedCardIdx = -1;
                            }
                        }
                    }
                }
            }
            else if (ScreenAnalyzer.activeScanner is ScannerCactpot)
            {
                boardBox = ScreenAnalyzer.scannerCactpot.GetBoardBox();

                // solver logic
                if (ScreenAnalyzer.scannerCactpot.cachedGameState.numRevealed > 3)
                {
                    CactpotGame.FindBestLine(ScreenAnalyzer.scannerCactpot.cachedGameState.board, out int fromIdx, out int toIdx);
                    Logger.WriteLine("  suggested line: [{0}] -> [{1}]", fromIdx, toIdx);

                    if (fromIdx >= 0 && toIdx >= 0)
                    {
                        var newMarker = new ScreenCactpotVM() { Duration = settingsDB.markerDurationCactpot };
                        Rectangle gameFromBox = ScreenAnalyzer.scannerCactpot.GetCircleBox(fromIdx);
                        Rectangle gameToBox = ScreenAnalyzer.scannerCactpot.GetCircleBox(toIdx);

                        Rectangle gameCombinedBox = Rectangle.Union(gameFromBox, gameToBox);
                        AssignGameBoundsToMarker(newMarker, gameCombinedBox);

                        newMarker.Line =
                            (gameFromBox.X == gameToBox.X) ? ScreenCactpotVM.LineType.Vertical :
                            (gameFromBox.Y == gameToBox.Y) ? ScreenCactpotVM.LineType.Horizontal :
                            (gameFromBox.X < gameToBox.X) ? ScreenCactpotVM.LineType.DiagSE :
                            ScreenCactpotVM.LineType.DiagSW;
                        MarkerCactpotLine = newMarker;
                    }
                }
                else
                {
                    int markerPos = CactpotGame.FindNextCircle(ScreenAnalyzer.scannerCactpot.cachedGameState.board);
                    Logger.WriteLine("  suggested move: [{0}]", markerPos);

                    if (markerPos >= 0)
                    {
                        Rectangle gameBoardPos = ScreenAnalyzer.scannerCactpot.GetCircleBox(markerPos);

                        var newMarker = new ScreenCoordVM() { Duration = settingsDB.markerDurationCactpot };
                        AssignGameBoundsToMarker(newMarker, gameBoardPos);
                        MarkerCactpotCircle = newMarker;
                    }
                }

                Board.SuspendNotifies();
                for (int Idx = 0; Idx < ScreenAnalyzer.scannerCactpot.cachedGameState.board.Length; Idx++)
                {
                    Board[Idx].Card.CardModel = null;
                    Board[Idx].CactpotNum = ScreenAnalyzer.scannerCactpot.cachedGameState.board[Idx];
                }
                Board.ResumeNotifies();
            }

            // update overlay location if needed
            if (!boardBox.IsEmpty && canMoveCapturePanelOnScan)
            {
                canMoveCapturePanelOnScan = false;

                var newMarker = new ScreenCoordVM() { DrawMode = ScreenCoordVM.Mode.AdjustedCapturePanel };
                AssignGameBoundsToMarker(newMarker, boardBox, 0);
                MarkerCapturePanel = newMarker;
            }

            // update what's needed
            if ((updateFlags & TriadGameScreenMemory.EUpdateFlags.Modifiers) != TriadGameScreenMemory.EUpdateFlags.None)
            {
                UpdateCachedText();
            }

            if ((updateFlags & TriadGameScreenMemory.EUpdateFlags.BlueDeck) != TriadGameScreenMemory.EUpdateFlags.None)
            {
                SyncDeckVM(BlueDeck, ScreenAnalyzer.scannerTriad.cachedGameState.blueDeck);
            }

            if ((updateFlags & TriadGameScreenMemory.EUpdateFlags.RedDeck) != TriadGameScreenMemory.EUpdateFlags.None)
            {
                UpdateRedDeckDetails();
            }

            if ((updateFlags & TriadGameScreenMemory.EUpdateFlags.Board) != TriadGameScreenMemory.EUpdateFlags.None)
            {
                Board.SuspendNotifies();
                for (int Idx = 0; Idx < ScreenMemory.gameState.board.Length; Idx++)
                {
                    Board[Idx].CactpotNum = 0;
                    Board[Idx].Card.Assign(ScreenMemory.gameState.board[Idx]);
                    Board[Idx].Card.IsShowingDetails = false;
                }
                Board.ResumeNotifies();
            }

            if ((updateFlags & TriadGameScreenMemory.EUpdateFlags.SwapWarning) != TriadGameScreenMemory.EUpdateFlags.None)
            {
                Rectangle ruleRect = ScreenAnalyzer.scannerTriad.GetRuleBox();
                if (gameWindowRect.Width > 0 && ruleRect.Width > 0)
                {
                    var newMarker = new ScreenCoordVM() { DrawMode = ScreenCoordVM.Mode.SwapWarning, Duration = settingsDB.markerDurationSwap };
                    AssignGamePosToMarker(newMarker, ruleRect.Left, ruleRect.Top);
                    MarkerSwapWarning = newMarker;
                }
            }

            if ((updateFlags & TriadGameScreenMemory.EUpdateFlags.SwapHints) != TriadGameScreenMemory.EUpdateFlags.None)
            {
                Rectangle gameDeckPos = ScreenAnalyzer.scannerTriad.GetBlueCardBox(ScreenMemory.swappedBlueCardIdx);

                var newMarker = new ScreenCoordVM() { Duration = settingsDB.markerDurationCard };
                AssignGameBoundsToMarker(newMarker, gameDeckPos, -10);
                MarkerSwapCard = newMarker;
            }

            if (IsUsingAutoScan())
            {
                canStopAutoCapture = false;
                canRunAutoCapture = false;
                timerAutoScan.IsEnabled = true;
                TimerAutoScan_Tick(null, null);
            }
        }

        private void UpdateCachedText()
        {
            string desc = "";
            foreach (TriadGameModifier mod in ScreenMemory.gameSolver.simulation.modifiers)
            {
                if (desc.Length > 0) { desc += ", "; }
                desc += mod.GetLocalizedName();
            }

            DescRules = string.Format(loc.strings.OverlayForm_Details_Rules, (desc.Length > 0) ? desc : loc.strings.OverlayForm_Dynamic_RulesWaiting);

            var npcOb = MainWindow.GameModel.Npc;
            DescNpc = string.Format(loc.strings.OverlayForm_Details_Npc, (npcOb != null) ? npcOb.Name.GetLocalized() : loc.strings.OverlayForm_Dynamic_NpcUnknown);
        }

        private void UpdateRedDeckDetails()
        {
            var modelProxyDB = ModelProxyDB.Get();

            if (ScreenMemory.deckRed == null || ScreenMemory.deckRed.deck == null)
            {
                SyncDeckVM(RedDeck, null);
                SyncDeckVM(RedKnownCards, null);
                SyncDeckVM(RedUnknownCards, null);

                NumRedPlaced = 0;
                NumRedVarPlaced = 0;
            }
            else
            {
                SyncDeckVM(RedDeck, ScreenMemory.deckRed.cards);

                SyncDeckVM(RedKnownCards, ScreenMemory.deckRed.deck.knownCards);
                int deckIdx = 5;
                for (int idx = 0; idx < RedKnownCards.Cards.Count; idx++, deckIdx++)
                {
                    RedKnownCards.Cards[idx].IsPreview = ScreenMemory.deckRed.IsPlaced(deckIdx);

                    if (ScreenMemory.deckRed.swappedCardIdx == deckIdx)
                    {
                        RedKnownCards.Cards[idx].CardModel = modelProxyDB.GetCardProxy(ScreenMemory.deckRed.swappedCard);
                    }
                }

                // 如果 NPC 是"玩家"（ID 130）且 unknownCardPool 很大，只顯示前 5 張
                var npcOb = MainWindow.GameModel.Npc;
                List<TriadCard> cardsToShow = ScreenMemory.deckRed.deck.unknownCardPool;
                const int maxCardsToShow = 5;
                if (npcOb != null && npcOb.Id == 130 && cardsToShow.Count > maxCardsToShow)
                {
                    cardsToShow = cardsToShow.Take(maxCardsToShow).ToList();
                }

                SyncDeckVM(RedUnknownCards, cardsToShow);
                for (int idx = 0; idx < RedUnknownCards.Cards.Count; idx++, deckIdx++)
                {
                    RedUnknownCards.Cards[idx].IsPreview = ScreenMemory.deckRed.IsPlaced(deckIdx);

                    if (ScreenMemory.deckRed.swappedCardIdx == deckIdx)
                    {
                        RedUnknownCards.Cards[idx].CardModel = modelProxyDB.GetCardProxy(ScreenMemory.deckRed.swappedCard);
                    }
                }

                NumRedPlaced = ScreenMemory.deckRed.numPlaced;
                NumRedVarPlaced = ScreenMemory.deckRed.numUnknownPlaced;
            }
        }

        private void TimerAutoScan_Tick(object sender, EventArgs e)
        {
            bool bDebugMode = false;

            bool useVerboseLogs = Logger.IsSuperVerbose();
            bool scannedTimer = false;
            bool scannedFull = false;
            if (useVerboseLogs)
            {
                perfTimer.Restart();
            }

            UpdateAutoScanState();

            bool attemptScan = (ScreenAnalyzer != null) && (ScreenAnalyzer.activeScanner == null || ScreenAnalyzer.activeScanner is ScannerTriad);
            if (attemptScan)
            {
                if (timerAutoScanUpkeep.IsEnabled)
                {
                    // always retry in upkeep mode
                    if (useVerboseLogs) { Logger.WriteLine("Auto scan: upkeep, force scan!"); }
                }
                else if (ScreenAnalyzer.scannerTriad.cachedGameState == null ||
                    canStopAutoCapture && ScreenAnalyzer.scannerTriad.cachedGameState.turnState == ScannerTriad.ETurnState.MissingTimer)
                {
                    attemptScan = false;
                    canRunAutoCapture = false;
                    if (useVerboseLogs) { Logger.WriteLine("Auto scan: missing timer, no scan, no capture"); }

                    var isOverlayActive = MainWindow.PageScreenshot.IsOverlayActive;
                    var wantsAutoScan = IsUsingAutoScan();
                    if (isOverlayActive && wantsAutoScan)
                    {
                        Logger.WriteLine("Auto scan: entering upkeep mode");
                        timerAutoScanUpkeep.Start();
                    }
                    else
                    {
                        timerAutoScan.Stop();
                    }
                }
            }

            if (attemptScan)
            {
                Rectangle timerGameBox = ScreenAnalyzer.scannerTriad.GetTimerScanBox();
                ScreenAnalyzer.scanClipBounds = timerGameBox;

                ScreenAnalyzer.DoWork(ScreenAnalyzer.EMode.ScanTriad | ScreenAnalyzer.EMode.NeverResetCache, (int)ScannerTriad.EScanMode.TimerOnly);

                ScreenAnalyzer.scanClipBounds = Rectangle.Empty;
                canStopAutoCapture = true;
                scannedTimer = true;
            }

            UpdateAnalyzerDesc();

            if (ScreenAnalyzer != null && ScreenAnalyzer.scannerTriad.cachedGameState != null && IsUsingAutoScan())
            {
                ScannerTriad.ETurnState turnState = ScreenAnalyzer.scannerTriad.cachedGameState.turnState;
                if (turnState != ScannerTriad.ETurnState.MissingTimer && timerAutoScanUpkeep.IsEnabled)
                {
                    Logger.WriteLine("Auto scan: aborting upkeep mode (scanned)");
                    timerAutoScanUpkeep.Stop();
                }

                if (turnState == ScannerTriad.ETurnState.Waiting)
                {
                    canRunAutoCapture = true;
                    if (useVerboseLogs) { Logger.WriteLine("Auto scan: in Waiting state, can capture"); }
                }
                else if (turnState == ScannerTriad.ETurnState.Active)
                {
                    if (canRunAutoCapture)
                    {
                        bool bIsMouseOverGrid = IsCursorInScanArea();
                        if (bDebugMode) { Logger.WriteLine("Checking auto scan: mouse:{0}, state:{1}", bIsMouseOverGrid ? "OverGrid" : "ok", ScreenAnalyzer.GetCurrentState()); }

                        if (!bIsMouseOverGrid && ScreenAnalyzer.GetCurrentState() == ScreenAnalyzer.EState.NoErrors)
                        {
                            if (useVerboseLogs) { Logger.WriteLine("Auto scan: in Active state, no capture"); }
                            canRunAutoCapture = false;
                            scannedFull = true;
                            CommandCapture.Execute(null);
                        }
                    }
                }
            }

            if (useVerboseLogs)
            {
                perfTimer.Stop();

                if (scannedFull || scannedTimer)
                {
                    Logger.WriteLine("Auto scan stats: time:{0}ms, scannedTimer:{1}, scannedFull:{2}", perfTimer.ElapsedMilliseconds, scannedTimer, scannedFull);
                }
            }
        }

        private void TimerAutoScanUpkeep_Tick(object sender, EventArgs e)
        {
            Logger.WriteLine("Auto scan: upkeep mode timed out");
            DisableAutoScanTimers();
        }

        private void DisableAutoScanTimers()
        {
            Logger.WriteLine("Auto scan: disabled");
            canRunAutoCapture = false;
            timerAutoScanUpkeep.Stop();
            timerAutoScan.Stop();
            UpdateAutoScanState();
        }

        private void SyncDeckVM(CardCollectionViewModel deckVM, IList<TriadCard> cards)
        {
            if (cards == null)
            {
                deckVM.Cards.Clear();
                return;
            }

            while (deckVM.Cards.Count > cards.Count)
            {
                deckVM.Cards.RemoveAt(deckVM.Cards.Count - 1);
            }

            while (deckVM.Cards.Count < cards.Count)
            {
                deckVM.Cards.Add(new CardViewModel());
            }

            var modelProxyDB = ModelProxyDB.Get();
            int hiddenCardId = TriadCardDB.Get().hiddenCard.Id;

            for (int idx = 0; idx < cards.Count; idx++)
            {
                var cardVM = deckVM.Cards[idx];
                cardVM.CardModel = modelProxyDB.GetCardProxy(cards[idx]);
                cardVM.IsHidden = cards[idx]?.Id == hiddenCardId;
            }
        }

        private void AssignGameBoundsToMarker(ScreenCoordVM markerVM, Rectangle gameBounds, int inflateSize = 10)
        {
            Rectangle screenBounds = ScreenAnalyzer.ConvertGameToScreen(gameBounds);
            if (screenBounds.Width == 0)
            {
                // screen reader not initialized / not tied to game window
                screenBounds = new Rectangle(gameBounds.Location, gameBounds.Size);
            }

            screenBounds.Inflate(inflateSize, inflateSize);

            markerVM.ScreenCoords = screenBounds.Location;
            markerVM.ScreenSize = screenBounds.Size;
        }

        private void AssignGamePosToMarker(ScreenCoordVM markerVM, int gamePosX, int gamePosY)
        {
            Rectangle screenBounds = ScreenAnalyzer.ConvertGameToScreen(new Rectangle(gamePosX, gamePosY, 100, 100));
            if (screenBounds.Width == 0)
            {
                // screen reader not initialized / not tied to game window
                screenBounds = new Rectangle(gamePosX, gamePosY, 0, 0);
            }

            markerVM.ScreenCoords = screenBounds.Location;
            markerVM.ScreenSize = System.Drawing.Size.Empty;
        }

        private bool IsCursorInScanArea()
        {
            Rectangle screenScanArea = ScreenAnalyzer.ConvertGameToScreen(ScreenAnalyzer.currentScanArea);
            return ViewModelServices.OverlayWindow.IsCursorInside(screenScanArea);
        }

        private bool IsUsingAutoScan()
        {
            bool bIsAutoScanAllowed = (ScreenAnalyzer == null) || (ScreenAnalyzer.activeScanner is ScannerTriad);
            return useAutoScan && bIsAutoScanAllowed;
        }

        private void UpdateAutoScanState()
        {
            bool newIsActive = IsUsingAutoScan() && (ScreenAnalyzer != null);
            if (newIsActive)
            {
                if (timerAutoScanUpkeep.IsEnabled)
                {
                    // always active during upkeep
                }
                else if (ScreenAnalyzer.scannerTriad.cachedGameState != null)
                {
                    newIsActive = ScreenAnalyzer.scannerTriad.cachedGameState.turnState != ScannerTriad.ETurnState.MissingTimer;
                }
            }

            IsAutoScanActive = newIsActive;
        }

        private BitmapSource FindOrAddIcon(Icon icon)
        {
            if (!cachedIcons.ContainsKey(icon))
            {
                var bitmap = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                cachedIcons.Add(icon, bitmap);
            }

            return cachedIcons[icon];
        }

        private void UpdateAnalyzerDesc()
        {
            if (ScreenAnalyzer == null)
            {
                return;
            }

            var showState = ScreenAnalyzer.GetCurrentState();
            switch (showState)
            {
                case ScreenAnalyzer.EState.NoInputImage:
                    AnalyzerStateIcon = FindOrAddIcon(SystemIcons.Error);
                    switch (ScreenAnalyzer.screenReader.currentState)
                    {
                        case ScreenReader.EState.MissingGameProcess: DescAnalyzerState = loc.strings.OverlayForm_Dynamic_Status_MissingGameProcess; break;
                        case ScreenReader.EState.MissingGameWindow: DescAnalyzerState = loc.strings.OverlayForm_Dynamic_Status_MissingGameWindow; break;
                        default: DescAnalyzerState = loc.strings.OverlayForm_Dynamic_Status_NoInputImage; break;
                    }
                    break;

                case ScreenAnalyzer.EState.NoScannerMatch:
                    AnalyzerStateIcon = FindOrAddIcon(SystemIcons.Error);
                    DescAnalyzerState = loc.strings.OverlayForm_Dynamic_Status_NoScannerMatch;
                    break;

                case ScreenAnalyzer.EState.UnknownHash:
                    AnalyzerStateIcon = FindOrAddIcon(SystemIcons.Warning);
                    DescAnalyzerState = loc.strings.OverlayForm_Dynamic_Status_UnknownHash;
                    break;

                case ScreenAnalyzer.EState.ScannerErrors:
                    AnalyzerStateIcon = FindOrAddIcon(SystemIcons.Error);
                    DescAnalyzerState = loc.strings.OverlayForm_Dynamic_Status_ScannerErrors;

                    if (ScreenAnalyzer.activeScanner is ScannerTriad)
                    {
                        switch (ScreenAnalyzer.scannerTriad.cachedScanError)
                        {
                            case ScannerTriad.EScanError.MissingGrid: DescAnalyzerState = loc.strings.OverlayForm_Dynamic_Status_MissingGrid; break;
                            case ScannerTriad.EScanError.MissingCards: DescAnalyzerState = loc.strings.OverlayForm_Dynamic_Status_MissingCards; break;
                            case ScannerTriad.EScanError.FailedCardMatching:
                                DescAnalyzerState = loc.strings.OverlayForm_Dynamic_Status_FailedCardMatching;
                                AnalyzerStateIcon = FindOrAddIcon(SystemIcons.Warning);
                                break;

                            default: break;
                        }
                    }
                    break;

                default:
                    {
                        string npcDesc = (MainWindow.GameModel.Npc != null) ? (MainWindow.GameModel.Npc.Name.GetLocalized() + ": ") : "";
                        AnalyzerStateIcon = FindOrAddIcon(SystemIcons.Information);

                        if (ScreenAnalyzer.activeScanner == null || ScreenAnalyzer.activeScanner.cachedGameStateBase == null)
                        {
                            DescAnalyzerState = npcDesc + loc.strings.OverlayForm_Dynamic_Status_Ready;
                        }
                        else if (ScreenAnalyzer.activeScanner is ScannerTriad)
                        {
                            switch (ScreenAnalyzer.scannerTriad.cachedGameState.turnState)
                            {
                                case ScannerTriad.ETurnState.MissingTimer:
                                    DescAnalyzerState = npcDesc + loc.strings.OverlayForm_Dynamic_Status_Ready;
                                    break;

                                case ScannerTriad.ETurnState.Waiting:
                                    DescAnalyzerState = npcDesc + loc.strings.OverlayForm_Dynamic_Status_WaitingForTurn;
                                    AnalyzerStateIcon = FindOrAddIcon(SystemIcons.Shield);
                                    break;

                                default:
                                    if (IsUsingAutoScan() && IsCursorInScanArea())
                                    {
                                        DescAnalyzerState = loc.strings.OverlayForm_Dynamic_Status_AutoScanMouseOverBoard;
                                        AnalyzerStateIcon = FindOrAddIcon(SystemIcons.Warning);
                                    }
                                    else
                                    {
                                        DescAnalyzerState = npcDesc + loc.strings.OverlayForm_Dynamic_Status_ActiveTurn;
                                    }
                                    break;
                            }
                        }
                        else if (ScreenAnalyzer.activeScanner is ScannerCactpot)
                        {
                            DescAnalyzerState = loc.strings.OverlayForm_Dynamic_Status_CactpotReady;
                        }
                        else
                        {
                            DescAnalyzerState = npcDesc + loc.strings.OverlayForm_Dynamic_Status_Ready;
                        }
                    }
                    break;
            }
        }
    }
}
