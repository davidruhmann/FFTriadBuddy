using System;
using System.Collections.Generic;
using MgAl2O4.Utils;

namespace FFTriadBuddy
{
    public enum ETriadDeckState
    {
        Valid,
        MissingCards,
        HasDuplicates,
        TooMany4Star,
        TooMany5Star,
    };

    public class TriadDeck
    {
        public List<TriadCard> knownCards;
        public List<TriadCard> unknownCardPool;
        public string deckId;

        public TriadDeck()
        {
            knownCards = new List<TriadCard>();
            unknownCardPool = new List<TriadCard>();
        }

        public TriadDeck(List<TriadCard> knownCards, List<TriadCard> unknownCardPool)
        {
            this.knownCards = new List<TriadCard>();
            this.unknownCardPool = new List<TriadCard>();

            this.knownCards.AddRange(knownCards);
            this.unknownCardPool.AddRange(unknownCardPool);
            UpdateDeckId();
        }

        public TriadDeck(IEnumerable<TriadCard> knownCards)
        {
            this.knownCards = new List<TriadCard>();
            unknownCardPool = new List<TriadCard>();

            this.knownCards.AddRange(knownCards);
            UpdateDeckId();
        }

        public TriadDeck(IEnumerable<int> knownCardIds, IEnumerable<int> unknownCardlIds)
        {
            TriadCardDB cardDB = TriadCardDB.Get();

            knownCards = new List<TriadCard>();
            foreach (int id in knownCardIds)
            {
                TriadCard card = cardDB.cards[id];
                if (card != null && card.IsValid())
                {
                    knownCards.Add(card);
                }
            }

            unknownCardPool = new List<TriadCard>();
            foreach (int id in unknownCardlIds)
            {
                TriadCard card = cardDB.cards[id];
                if (card != null && card.IsValid())
                {
                    unknownCardPool.Add(card);
                }
            }

            UpdateDeckId();
        }

        public TriadDeck(IEnumerable<int> knownCardIds)
        {
            TriadCardDB cardDB = TriadCardDB.Get();

            knownCards = new List<TriadCard>();
            foreach (int id in knownCardIds)
            {
                TriadCard card = cardDB.cards[id];
                if (card != null && card.IsValid())
                {
                    knownCards.Add(card);
                }
            }

            unknownCardPool = new List<TriadCard>();
            UpdateDeckId();
        }

        public ETriadDeckState GetDeckState()
        {
            PlayerSettingsDB playerDB = PlayerSettingsDB.Get();
            int[] rarityCounters = new int[5];

            for (int DeckIdx = 0; DeckIdx < knownCards.Count; DeckIdx++)
            {
                TriadCard deckCard = knownCards[DeckIdx];
                bool bIsOwned = playerDB.ownedCards.Contains(deckCard);
                if (!bIsOwned)
                {
                    return ETriadDeckState.MissingCards;
                }

                for (int TestIdx = 0; TestIdx < knownCards.Count; TestIdx++)
                {
                    if ((TestIdx != DeckIdx) && knownCards[TestIdx].Equals(deckCard))
                    {
                        return ETriadDeckState.HasDuplicates;
                    }
                }

                rarityCounters[(int)deckCard.Rarity]++;
            }

            int numRare5 = rarityCounters[(int)ETriadCardRarity.Legendary];
            int numRare45 = rarityCounters[(int)ETriadCardRarity.Epic] + numRare5;

            if (numRare5 > 1)
            {
                return ETriadDeckState.TooMany5Star;
            }
            else if (numRare45 > 2)
            {
                return ETriadDeckState.TooMany4Star;
            }

            return ETriadDeckState.Valid;
        }

        public TriadCard GetCard(int Idx)
        {
            if (Idx < knownCards.Count)
            {
                return knownCards[Idx];
            }
            else if (Idx < (knownCards.Count + unknownCardPool.Count))
            {
                return unknownCardPool[Idx - knownCards.Count];
            }

            return null;
        }

        public int GetCardIndex(TriadCard card)
        {
            int cardIdx = knownCards.IndexOf(card);
            if (cardIdx >= 0)
            {
                return cardIdx;
            }

            cardIdx = unknownCardPool.IndexOf(card);
            if (cardIdx >= 0)
            {
                return cardIdx + knownCards.Count;
            }

            return -1;
        }

        public bool SetCard(int Idx, TriadCard card)
        {
            bool bResult = false;
            if (Idx < knownCards.Count)
            {
                knownCards[Idx] = card;
                bResult = true;
            }
            else if (Idx < (knownCards.Count + unknownCardPool.Count))
            {
                unknownCardPool[Idx - knownCards.Count] = card;
                bResult = true;
            }

            return bResult;
        }

        public int GetPower()
        {
            int SumRating = 0;
            foreach (TriadCard card in knownCards)
            {
                SumRating += (int)card.Rarity + 1;
            }

            foreach (TriadCard card in unknownCardPool)
            {
                SumRating += (int)card.Rarity + 1;
            }

            int NumCards = knownCards.Count + unknownCardPool.Count;
            int DeckPower = (NumCards > 0) ? System.Math.Min(System.Math.Max((SumRating * 2 / NumCards), 1), 10) : 1;

            return DeckPower;
        }

        public void UpdateDeckId()
        {
            deckId = "K";

            List<TriadCard> sortedList = new List<TriadCard>();
            sortedList.AddRange(knownCards);
            sortedList.Sort((a, b) => a.Id.CompareTo(b.Id));

            foreach (TriadCard card in sortedList)
            {
                deckId += ":";
                deckId += card.Id;
            }

            deckId += "U";

            sortedList.Clear();
            sortedList.AddRange(unknownCardPool);
            sortedList.Sort((a, b) => a.Id.CompareTo(b.Id));

            foreach (TriadCard card in sortedList)
            {
                deckId += ":";
                deckId += card.Id;
            }
        }

        public override bool Equals(object obj)
        {
            return Equals(obj as TriadDeck);
        }

        public bool Equals(TriadDeck otherDeck)
        {
            if (deckId != null && otherDeck.deckId != null)
            {
                return deckId.Equals(otherDeck.deckId);
            }

            if ((knownCards.Count != otherDeck.knownCards.Count) ||
                (unknownCardPool.Count != otherDeck.unknownCardPool.Count))
            {
                return false;
            }

            for (int Idx = 0; Idx < knownCards.Count; Idx++)
            {
                if (!knownCards[Idx].Equals(otherDeck.knownCards[Idx]))
                {
                    return false;
                }
            }

            for (int Idx = 0; Idx < unknownCardPool.Count; Idx++)
            {
                if (!unknownCardPool[Idx].Equals(otherDeck.unknownCardPool[Idx]))
                {
                    return false;
                }
            }

            return true;
        }

        public override int GetHashCode()
        {
            var hashCode = 739328532;
            hashCode = hashCode * -1521134295 + EqualityComparer<List<TriadCard>>.Default.GetHashCode(knownCards);
            hashCode = hashCode * -1521134295 + EqualityComparer<List<TriadCard>>.Default.GetHashCode(unknownCardPool);
            return hashCode;
        }

        public override string ToString()
        {
            string desc = "";
            foreach (TriadCard card in knownCards)
            {
                desc += card.ToShortCodeString() + ", ";
            }

            desc = (desc.Length > 2) ? desc.Remove(desc.Length - 2, 2) : "(none)";

            if (unknownCardPool.Count > 0)
            {
                desc += " + unknown(";
                foreach (TriadCard card in unknownCardPool)
                {
                    desc += card.ToShortCodeString() + ", ";
                }

                desc = desc.Remove(desc.Length - 2, 2);
                desc += ")";
            }

            int power = GetPower();
            desc += ", power:" + power;

            return desc;
        }
    }

    public class TriadDeckNamed : TriadDeck
    {
        public string Name;

        public TriadDeckNamed() { }
        public TriadDeckNamed(TriadDeck copyFrom) : base(copyFrom.knownCards)
        {
        }
    }

    public abstract class TriadDeckInstance
    {
        public abstract void OnCardPlacedFast(int Idx);
        public abstract int GetFirstAvailableCardFast();
        public abstract TriadCard GetCard(int Idx);
        public abstract int GetCardIndex(TriadCard card);
        public abstract TriadDeckInstance CreateCopy();

        public TriadDeck deck;
        public int availableCardMask;
        public int numUnknownPlaced;
        public int numPlaced;

        // manual, player = 5
        // manual, npc = (up to 5 fixed) + (up to 5 variable)
        // screen, npc = (up to 5 hidden) + (up to 5 fixed) + (up to 5 variable)
        public const int maxAvailableCards = 15;

        public bool IsPlaced(int cardIdx)
        {
            return (availableCardMask & (1 << cardIdx)) == 0;
        }

        public TriadCard GetFirstAvailableCard()
        {
            int cardIdx = GetFirstAvailableCardFast();
            return (cardIdx < 0) ? null : GetCard(cardIdx);
        }

        public List<TriadCard> GetAvailableCards()
        {
            List<TriadCard> cards = new List<TriadCard>();
            for (int Idx = 0; Idx < maxAvailableCards; Idx++)
            {
                bool bIsAvailable = (availableCardMask & (1 << Idx)) != 0;
                if (bIsAvailable)
                {
                    TriadCard card = GetCard(Idx);
                    cards.Add(card);
                }
            }

            return cards;
        }
    }

    public class TriadDeckInstanceManual : TriadDeckInstance
    {
        public TriadDeckInstanceManual(TriadDeck deck)
        {
            this.deck = deck;
            numUnknownPlaced = 0;
            numPlaced = 0;
            availableCardMask = (1 << (deck.knownCards.Count + deck.unknownCardPool.Count)) - 1;
        }

        public TriadDeckInstanceManual(TriadDeckInstanceManual copyFrom)
        {
            deck = copyFrom.deck;
            numUnknownPlaced = copyFrom.numUnknownPlaced;
            numPlaced = copyFrom.numPlaced;
            availableCardMask = copyFrom.availableCardMask;
        }

        public override TriadDeckInstance CreateCopy()
        {
            TriadDeckInstanceManual deckCopy = new TriadDeckInstanceManual(this);
            return deckCopy;
        }

        public override void OnCardPlacedFast(int cardIdx)
        {
            availableCardMask &= ~(1 << cardIdx);
            numPlaced++;

            if (cardIdx >= deck.knownCards.Count)
            {
                const int maxCardsToPlace = ((TriadGameSimulationState.boardSize * TriadGameSimulationState.boardSize) / 2) + 1;
                int maxUnknownToPlace = maxCardsToPlace - deck.knownCards.Count;

                numUnknownPlaced++;
                if (numUnknownPlaced >= maxUnknownToPlace)
                {
                    // 如果 knownCards 為空，只清空 unknownCardPool 的位，但保留已知卡牌的位（如果有的話）
                    if (deck.knownCards.Count > 0)
                    {
                        availableCardMask &= ((1 << deck.knownCards.Count) - 1);
                    }
                    else
                    {
                        // 如果 knownCards 為空，清空所有 unknownCardPool 的位
                        // 但這不應該發生，因為如果 knownCards 為空，應該還有 unknownCardPool
                        // 為了安全起見，只清空 unknownCardPool 的位（從 knownCards.Count 開始）
                        int firstUnknownPoolIdx = deck.knownCards.Count;
                        int unknownPoolMask = ((1 << deck.unknownCardPool.Count) - 1) << firstUnknownPoolIdx;
                        availableCardMask &= ~unknownPoolMask;
                    }
                }
            }
        }

        public override int GetFirstAvailableCardFast()
        {
            // 先檢查 knownCards
            for (int Idx = 0; Idx < deck.knownCards.Count; Idx++)
            {
                bool bIsAvailable = (availableCardMask & (1 << Idx)) != 0;
                if (bIsAvailable)
                {
                    return Idx;
                }
            }
            
            // 如果 knownCards 沒有可用的，檢查 unknownCardPool
            int firstUnknownPoolIdx = deck.knownCards.Count;
            int maxUnknownPoolBits = Math.Min(deck.unknownCardPool.Count, 31 - firstUnknownPoolIdx);
            for (int Idx = 0; Idx < maxUnknownPoolBits; Idx++)
            {
                int cardIdx = firstUnknownPoolIdx + Idx;
                bool bIsAvailable = (availableCardMask & (1 << cardIdx)) != 0;
                if (bIsAvailable)
                {
                    return cardIdx;
                }
            }

            return -1;
        }

        public override TriadCard GetCard(int Idx)
        {
            return deck.GetCard(Idx);
        }

        public override int GetCardIndex(TriadCard card)
        {
            int cardIdx = deck.knownCards.IndexOf(card);
            if (cardIdx < 0)
            {
                cardIdx = deck.unknownCardPool.IndexOf(card) + deck.knownCards.Count;
            }

            return cardIdx;
        }

        public override string ToString()
        {
            string desc = "Placed: " + numPlaced + ", Available: ";

            if (availableCardMask > 0)
            {
                for (int Idx = 0; Idx < maxAvailableCards; Idx++)
                {
                    bool bIsAvailable = (availableCardMask & (1 << Idx)) != 0;
                    if (bIsAvailable)
                    {
                        TriadCard card = GetCard(Idx);
                        desc += card.ToShortCodeString() + ", ";
                    }
                }

                desc = desc.Remove(desc.Length - 2, 2);
            }
            else
            {
                desc += "none";
            }

            return desc;
        }
    }

    public class TriadDeckInstanceScreen : TriadDeckInstance
    {
        public TriadCard[] cards;
        public TriadCard swappedCard;
        public int unknownPoolMask;
        public int swappedCardIdx;

        public TriadDeckInstanceScreen()
        {
            cards = new TriadCard[5];
            availableCardMask = 0;
            unknownPoolMask = 0;
            numUnknownPlaced = 0;
            numPlaced = 0;
            swappedCardIdx = -1;
            swappedCard = null;
        }

        public TriadDeckInstanceScreen(TriadDeckInstanceScreen copyFrom)
        {
            cards = new TriadCard[copyFrom.cards.Length];
            for (int Idx = 0; Idx < copyFrom.cards.Length; Idx++)
            {
                cards[Idx] = copyFrom.cards[Idx];
            }

            deck = copyFrom.deck;
            numUnknownPlaced = copyFrom.numUnknownPlaced;
            numPlaced = copyFrom.numPlaced;
            availableCardMask = copyFrom.availableCardMask;
            unknownPoolMask = copyFrom.unknownPoolMask;
            swappedCardIdx = copyFrom.swappedCardIdx;
            swappedCard = copyFrom.swappedCard;
        }

        public override TriadDeckInstance CreateCopy()
        {
            TriadDeckInstanceScreen deckCopy = new TriadDeckInstanceScreen(this);
            return deckCopy;
        }

        public override int GetFirstAvailableCardFast()
        {
            for (int Idx = 0; Idx < cards.Length; Idx++)
            {
                bool bIsAvailable = (availableCardMask & (1 << Idx)) != 0;
                if (bIsAvailable)
                {
                    return Idx;
                }
            }

            return -1;
        }

        public void UpdateAvailableCards(TriadCard[] screenCards, TriadCardInstance[] boardCards = null, ETriadCardOwner? deckOwner = null)
        {
            int previousAvailableCardMask = availableCardMask; // Store previous mask for comparison
            // Save previous cards before copying new ones
            TriadCard[] previousCards = new TriadCard[cards.Length];
            Array.Copy(cards, previousCards, cards.Length);
            
            availableCardMask = 0;
            numPlaced = 0;
            numUnknownPlaced = 0;

            Array.Copy(screenCards, cards, 5);

            int hiddenCardId = TriadCardDB.Get().hiddenCard.Id;
            for (int Idx = 0; Idx < cards.Length; Idx++)
            {
                // 檢查這張卡牌是否在牌桌上（只檢查對應所有者的卡牌）
                // 如果 deckOwner 為 null，則檢查所有卡牌（向後兼容）
                bool isCardOnBoard = false;
                int boardPosition = -1;
                ETriadCardOwner? cardOwnerOnBoard = null;
                if (boardCards != null)
                {
                    TriadCard cardToCheck = cards[Idx] ?? previousCards[Idx];
                    if (cardToCheck != null)
                    {
                        for (int boardIdx = 0; boardIdx < boardCards.Length; boardIdx++)
                        {
                            if (boardCards[boardIdx] != null && boardCards[boardIdx].card == cardToCheck)
                            {
                                // 如果指定了 deckOwner，只檢查該所有者的卡牌
                                if (!deckOwner.HasValue || boardCards[boardIdx].owner == deckOwner.Value)
                                {
                                    isCardOnBoard = true;
                                    boardPosition = boardIdx;
                                    cardOwnerOnBoard = boardCards[boardIdx].owner;
                                    break;
                                }
                            }
                        }
                    }
                }
                
                if (cards[Idx] != null)
                {
                    if (cards[Idx].Id != hiddenCardId)
                    {
                        // 只有在卡牌不在牌桌上時，才標記為可用
                        if (!isCardOnBoard)
                        {
                            availableCardMask |= (1 << Idx);
                        }
                        else
                        {
                            // 卡牌在牌桌上，標記為已放置
                            // 注意：即使卡牌在 screenCards 中仍然顯示，如果它在牌桌上，我們也不應該標記為可用
                            // 這確保已使用的卡牌不會被再次建議
                            numPlaced++;
                        }
                    }
                }
                else
                {
                    // If card is null, check if it's actually placed on the board
                    if (!isCardOnBoard)
                    {
                        // If not on board, and it's null in screenCards, it means it's either hidden or truly gone.
                        // For blue player, if it was previously available, keep it available unless explicitly placed.
                        // This prevents availableCardMask from incorrectly becoming 0 when cards are just hidden.
                        if ((previousAvailableCardMask & (1 << Idx)) != 0)
                        {
                            availableCardMask |= (1 << Idx); // Keep it available if it was before
                        }
                        else
                        {
                            numPlaced++; // Only count as placed if it wasn't available before
                        }
                    }
                    else
                    {
                        numPlaced++; // Card is on board, so it's placed
                    }
                }
            }
        }

        public void SetSwappedCard(TriadCard swappedCard, int swappedCardIdx)
        {
            this.swappedCard = swappedCard;
            this.swappedCardIdx = swappedCardIdx;
            unknownPoolMask &= ~(1 << swappedCardIdx);
        }

        public override void OnCardPlacedFast(int cardIdx)
        {
            int cardMask = (1 << cardIdx);
            availableCardMask &= ~cardMask;

            if (deck != null)
            {
                bool bIsUnknown = (unknownPoolMask & cardMask) != 0;
                if (bIsUnknown)
                {
                    numUnknownPlaced++;

                    int maxUnknownToUse = cards.Length - deck.knownCards.Count;
                    if (numUnknownPlaced >= maxUnknownToUse)
                    {
                        availableCardMask &= ~unknownPoolMask;
                    }
                }
            }
        }

        public override TriadCard GetCard(int Idx)
        {
            return (Idx < 0) ? null :
                (Idx == swappedCardIdx) ? swappedCard :
                (Idx < cards.Length) ? cards[Idx] :
                (deck != null) ? deck.GetCard(Idx - cards.Length) :
                null;
        }

        public override int GetCardIndex(TriadCard card)
        {
            if (card == swappedCard)
            {
                return swappedCardIdx;
            }

            int cardIdx = Array.IndexOf(cards, card);
            if (cardIdx < 0 && deck != null)
            {
                cardIdx = deck.GetCardIndex(card);
                if (cardIdx >= 0)
                {
                    cardIdx += cards.Length;
                }
            }

            return cardIdx;
        }

        public override string ToString()
        {
            string desc = "[SCREEN] Available: ";

            if (availableCardMask > 0)
            {
                for (int Idx = 0; Idx < cards.Length; Idx++)
                {
                    bool bIsAvailable = (availableCardMask & (1 << Idx)) != 0;
                    if (bIsAvailable)
                    {
                        TriadCard card = GetCard(Idx);
                        desc += (card != null ? card.Name.GetCodeName() : "") + (Idx == swappedCardIdx ? ":SWAP" : "") + ", ";
                    }
                }

                desc = desc.Remove(desc.Length - 2, 2);
            }
            else
            {
                desc += "none";
            }

            int visibleCardsMask = (cards != null) ? ((1 << cards.Length) - 1) : 0;
            bool hasHiddenCards = (availableCardMask & ~visibleCardsMask) != 0;
            if (hasHiddenCards)
            {
                desc += ", Unknown: ";
                if (deck != null)
                {
                    for (int Idx = cards.Length; Idx < maxAvailableCards; Idx++)
                    {
                        bool bIsAvailable = (availableCardMask & (1 << Idx)) != 0;
                        if (bIsAvailable)
                        {
                            TriadCard card = GetCard(Idx);
                            bool bIsKnownPool = (unknownPoolMask & (1 << Idx)) == 0;
                            desc += card.ToShortCodeString() + ":" + Idx + ":" + (bIsKnownPool ? "K" : "U") + (Idx == swappedCardIdx ? ":SWAP" : "") + ", ";
                        }
                    }

                    desc = desc.Remove(desc.Length - 2, 2);
                }
                else
                {
                    desc += "(missing deck!)";
                }
            }

            return desc;
        }

        public void LogAvailableCards(string deckName)
        {
            Logger.WriteLine(deckName + " state> numPlaced:" + numPlaced + ", numUnknownPlaced:" + numUnknownPlaced);
            for (int Idx = 0; Idx < maxAvailableCards; Idx++)
            {
                bool bIsAvailable = (availableCardMask & (1 << Idx)) != 0;
                bool bIsUnknown = (unknownPoolMask & (1 << Idx)) != 0;
                TriadCard card = GetCard(Idx);

                Logger.WriteLine("   [" + Idx + "]:" + (card != null ? card.Name.GetCodeName() : "??") +
                    (Idx == swappedCardIdx ? " (SWAP)" : bIsUnknown ? " (U)" : "") +
                    " => " + (bIsAvailable ? "available" : "nope"));
            }
        }
    }
}
