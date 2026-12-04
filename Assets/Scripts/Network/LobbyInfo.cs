using System;

// One lobby in the lobby list. A server writes this as JSON (LobbyStatus),
// the lobby list collects them (LobbyListServer) and the main menu shows them.
[Serializable]
public class LobbyInfo
{
    public string name;
    public string address;    // what JoinAddress gets: "wss://play.gamedoc.tech/lobby1" or "10.53.15.150:7777"
    public string transport;  // "ws" or "udp"
    public int players;
    public int maxPlayers;
    public int timeLeft;      // seconds left in the current round
    public bool matchOver;    // end screen, a new round starts soon
    public long updated;      // unix time (seconds) of the last update

    public bool IsFull => players >= maxPlayers;
}

// JsonUtility can't read a bare array, so the list is wrapped in an object.
[Serializable]
public class LobbyList
{
    public LobbyInfo[] lobbies = new LobbyInfo[0];
}
