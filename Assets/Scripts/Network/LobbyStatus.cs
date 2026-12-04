using System;
using System.IO;
using Unity.Netcode;
using UnityEngine;

// Runs on a server without its own player. Every few seconds it writes how the
// lobby is doing to a small JSON file, so the lobby list can show it.
// Several servers on one machine each write their own file in the same folder.
// Added by ConnectionMenu when the server starts; removed with it.
public class LobbyStatus : MonoBehaviour
{
    private const float WriteInterval = 2f;

    private string filePath;
    private float nextWrite;
    private LobbyInfo info;
    private LobbyListServer listServer;

    public void Begin(string lobbyName, string address, bool webSockets, ushort port, int listPort)
    {
        info = new LobbyInfo
        {
            name = lobbyName,
            address = address,
            transport = webSockets ? "ws" : "udp",
        };

        // The port is unique per server on one machine, so it makes a unique file name.
        Directory.CreateDirectory(ServerSettings.LobbyDir);
        filePath = Path.Combine(ServerSettings.LobbyDir, "lobby_" + port + ".json");

        Write();

        if (listPort > 0)
        {
            listServer = new LobbyListServer(ServerSettings.LobbyDir);

            if (listServer.Start(listPort))
                Debug.Log("Lobby list at http://127.0.0.1:" + listPort + "/lobbies (folder " + ServerSettings.LobbyDir + ")");
            else
                listServer = null;
        }
    }

    private void Update()
    {
        if (info == null || Time.unscaledTime < nextWrite)
            return;

        Write();
    }

    private void Write()
    {
        nextWrite = Time.unscaledTime + WriteInterval;

        NetworkManager nm = NetworkManager.Singleton;
        ConnectionMenu menu = ConnectionMenu.Instance;
        MatchManager match = MatchManager.Instance;

        info.players = nm != null && nm.IsServer ? nm.ConnectedClientsIds.Count : 0;
        info.maxPlayers = menu != null ? menu.MaxPlayers : 8;
        info.matchOver = match != null && match.IsSpawned && match.MatchOver;
        info.timeLeft = match != null && match.IsSpawned ? Mathf.CeilToInt(match.MatchTimeLeft) : 0;
        info.updated = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        try
        {
            File.WriteAllText(filePath, JsonUtility.ToJson(info));
        }
        catch (Exception e)
        {
            Debug.LogWarning("Could not write the lobby status: " + e.Message);
        }
    }

    private void OnDestroy()
    {
        listServer?.Stop();

        // Gone from the list straight away (after a crash the list drops it once it is old).
        if (!string.IsNullOrEmpty(filePath))
        {
            try { File.Delete(filePath); }
            catch (Exception) { }
        }
    }
}
