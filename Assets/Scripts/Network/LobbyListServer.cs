using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

// A very small web server that answers GET /lobbies with all lobbies on this
// machine as JSON: {"lobbies":[{...},{...}]}. It reads the files that every
// server writes (LobbyStatus), so it works no matter how many servers run.
// Behind Cloudflare Tunnel this becomes https://play.gamedoc.tech/lobbies.
//
// Plain TcpListener instead of HttpListener: works the same on Windows
// and Linux, without admin rights or URL reservations.
public class LobbyListServer
{
    // A file older than this belongs to a server that crashed or hangs.
    private const long StaleSeconds = 10;

    private readonly string folder;
    private TcpListener listener;
    private Thread thread;
    private volatile bool running;

    public LobbyListServer(string folder)
    {
        this.folder = folder;
    }

    public bool Start(int port)
    {
        try
        {
            listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
        }
        catch (Exception e)
        {
            // Usually another server on this machine already serves the list.
            Debug.LogWarning("Lobby list not started on port " + port + ": " + e.Message);
            listener = null;
            return false;
        }

        running = true;
        thread = new Thread(Run) { IsBackground = true, Name = "LobbyListServer" };
        thread.Start();
        return true;
    }

    public void Stop()
    {
        running = false;

        try { listener?.Stop(); }
        catch (Exception) { }

        listener = null;
    }

    private void Run()
    {
        while (running)
        {
            TcpClient client;

            try
            {
                client = listener.AcceptTcpClient();
            }
            catch (Exception)
            {
                // Stop() closes the listener, which ends up here.
                break;
            }

            try
            {
                Handle(client);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Lobby list request failed: " + e.Message);
            }
            finally
            {
                client.Close();
            }
        }
    }

    private void Handle(TcpClient client)
    {
        client.ReceiveTimeout = 2000;
        client.SendTimeout = 2000;
        NetworkStream stream = client.GetStream();

        string requestLine = ReadRequestLine(stream);

        if (requestLine == null)
            return;

        // "GET /lobbies HTTP/1.1"
        string[] parts = requestLine.Split(' ');
        string method = parts.Length > 0 ? parts[0] : "";
        string path = parts.Length > 1 ? parts[1] : "/";

        int query = path.IndexOf('?');
        if (query >= 0)
            path = path.Substring(0, query);

        if (method == "OPTIONS")
        {
            // Browser preflight (for a later WebGL version on another domain).
            Send(stream, "204 No Content", null);
        }
        else if (method != "GET")
        {
            Send(stream, "405 Method Not Allowed", "{\"error\":\"only GET\"}");
        }
        else if (path == "/" || path.TrimEnd('/').EndsWith("/lobbies"))
        {
            Send(stream, "200 OK", BuildList());
        }
        else
        {
            Send(stream, "404 Not Found", "{\"error\":\"not found\"}");
        }
    }

    // Reads the headers until the empty line and returns the first line.
    private static string ReadRequestLine(NetworkStream stream)
    {
        StringBuilder text = new StringBuilder();
        byte[] buffer = new byte[1024];

        while (text.Length < 8192)
        {
            int read = stream.Read(buffer, 0, buffer.Length);

            if (read <= 0)
                break;

            text.Append(Encoding.ASCII.GetString(buffer, 0, read));

            if (text.ToString().Contains("\r\n\r\n"))
                break;
        }

        string all = text.ToString();
        int end = all.IndexOf("\r\n", StringComparison.Ordinal);
        return end > 0 ? all.Substring(0, end) : null;
    }

    private string BuildList()
    {
        LobbyList list = new LobbyList();
        List<LobbyInfo> lobbies = new List<LobbyInfo>();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        if (Directory.Exists(folder))
        {
            foreach (string file in Directory.GetFiles(folder, "lobby_*.json"))
            {
                try
                {
                    LobbyInfo info = JsonUtility.FromJson<LobbyInfo>(File.ReadAllText(file));

                    if (info != null && now - info.updated <= StaleSeconds)
                        lobbies.Add(info);
                }
                catch (Exception)
                {
                    // Half-written or broken file: skip it, it is fine again next time.
                }
            }
        }

        lobbies.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
        list.lobbies = lobbies.ToArray();
        return JsonUtility.ToJson(list);
    }

    private static void Send(NetworkStream stream, string status, string json)
    {
        byte[] body = json != null ? Encoding.UTF8.GetBytes(json) : new byte[0];

        string headers =
            "HTTP/1.1 " + status + "\r\n" +
            "Content-Type: application/json; charset=utf-8\r\n" +
            "Content-Length: " + body.Length + "\r\n" +
            "Access-Control-Allow-Origin: *\r\n" +
            "Access-Control-Allow-Methods: GET, OPTIONS\r\n" +
            "Cache-Control: no-store\r\n" +
            "Connection: close\r\n\r\n";

        byte[] head = Encoding.ASCII.GetBytes(headers);
        stream.Write(head, 0, head.Length);
        stream.Write(body, 0, body.Length);
    }
}
