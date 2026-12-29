using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public enum SaveStage { Map, EnterNode, Battle, Shop, Event, Reward }

[Serializable]
public sealed class SaveData
{
    public const int Version = 1;
    public int saveVersion;
    public bool abandoned;
    public string gameVersion, savedUtc, scene;
    public SaveStage stage;
    public RunSaveData run;
    public TurnStartSnapshotData battle, turnStart;
    public List<ShopOffer> offers;
    public bool removalUsed;
    public int choice = -1;
    public List<string> rewards;
    public int guideIndex = -1;
    public List<string> guideKills;
    public string endMarker;
}

[Serializable]
public sealed class ShopOffer
{
    public string id;
    public int price, original;
    public bool discount, sold;
}

[Serializable]
public sealed class RunSaveData
{
    public int chapter, floor, hp, maxHP, currency, kills, damage;
    public bool tutorial, hasMap;
    public GeneratedMap map;
    public List<string> visited, next, deck;
    public string pending;
    public MapNodeType nodeType;

    public MapNodeData Validate(string scene, SaveStage stage)
    {
        if (chapter < 0 || hp < 1 || hp > maxHP || floor < -1 || currency < 0 ||
            deck == null || deck.Count == 0 || visited == null || next == null)
            throw new InvalidDataException("Invalid run data");
        if (!hasMap)
        {
            if (floor != -1 || !string.IsNullOrEmpty(pending) ||
                (stage != SaveStage.Map && scene != MapGenerator.TutorialScene))
                throw new InvalidDataException("Missing map");
            return null;
        }
        var nodes = new Dictionary<string, MapNodeData>();
        if (map.floors.Count == 0 || floor >= map.floors.Count)
            throw new InvalidDataException("Invalid floor");
        for (int f = 0; f < map.floors.Count; f++)
        {
            var row = map.floors[f].nodesInFloor;
            if (row.Count == 0) throw new InvalidDataException("Empty floor");
            for (int i = 0; i < row.Count; i++)
            {
                var node = row[i];
                if (node.floor != f || node.index != i) throw new InvalidDataException(node.Id);
                nodes.Add(node.Id, node);
                foreach (var link in node.outgoingPaths)
                    if (link.x != f + 1 || link.x >= map.floors.Count || link.y < 0 ||
                        link.y >= map.floors[link.x].nodesInFloor.Count)
                        throw new InvalidDataException("Invalid path");
            }
        }
        foreach (string id in visited) if (!nodes.ContainsKey(id)) throw new InvalidDataException(id);
        foreach (string id in next) if (!nodes.ContainsKey(id)) throw new InvalidDataException(id);
        if (stage == SaveStage.Map && string.IsNullOrEmpty(pending)) return null;
        if (stage == SaveStage.Map || !nodes.TryGetValue(pending, out var active) ||
            active.targetSceneName != scene || active.nodeType != nodeType)
            throw new InvalidDataException("Invalid pending node");
        return active;
    }
}

// Built exclusively from the starting menu's deck, never from a scene test pool.
internal sealed class SaveCards
{
    readonly Dictionary<string, CardData> cards = new();
    public SaveCards(CardDeckData deck)
    {
        foreach (var card in deck.InitialDeck) Add(card);
        foreach (var card in deck.AllAvailableCards) Add(card);
    }

    void Add(CardData card)
    {
        if (!card || string.IsNullOrWhiteSpace(card.cardID) ||
            (cards.TryGetValue(card.cardID, out var other) && other != card))
            throw new InvalidDataException("Missing or duplicate card ID: " + card?.cardID);
        cards[card.cardID] = card;
    }

    public CardData Get(string id) => cards.TryGetValue(id, out var card) ? card :
        throw new InvalidDataException("Unknown card: " + id);

    public static List<string> Ids(List<CardData> source) => source.ConvertAll(c => c.cardID);

    public void Convert(TurnStartSnapshotData data, bool loading)
    {
        if (data.roundCount < 1 || data.hp < 1 || data.monsters == null || data.cells == null)
            throw new InvalidDataException("Invalid battle snapshot");
        Pile(ref data.hand, ref data.handIds);
        Pile(ref data.drawPile, ref data.drawIds);
        Pile(ref data.discardPile, ref data.discardIds);
        Pile(ref data.exhaustPile, ref data.exhaustIds);
        Pile(ref data.specialCards, ref data.specialIds);

        void Pile(ref List<CardData> pile, ref List<string> ids)
        {
            if (!loading) ids = Ids(pile);
            var definitions = ids.ConvertAll(Get);
            if (loading) pile = definitions;
        }
    }
}
