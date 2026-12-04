using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.InputSystem;

// Network stats top right on screen (F3 or the options menu: on/off).
// F5 starts/stops a CSV recording, so every hosting architecture
// is measured in exactly the same way.
// Added automatically by ConnectionMenu.
public class NetworkStatsOverlay : MonoBehaviour
{
    [SerializeField] private float sampleInterval = 0.5f;

    // Other systems (lag compensation, simulator) can add a line here.
    public static readonly List<System.Func<string>> ExtraLines = new List<System.Func<string>>();

    private readonly List<string> lines = new List<string>();

    private int frames;
    private float frameTime;
    private float nextSample;

    private StreamWriter csv;
    private string csvPath;
    private float csvStartTime;

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;

        if (keyboard != null)
        {
            if (keyboard.f3Key.wasPressedThisFrame)
                GameSettings.SetShowNetStats(!GameSettings.ShowNetStats);

            if (keyboard.f5Key.wasPressedThisFrame)
                ToggleRecording();
        }

        frames++;
        frameTime += Time.unscaledDeltaTime;
        maxFrameTime = Mathf.Max(maxFrameTime, Time.unscaledDeltaTime);

        if (Time.unscaledTime >= nextSample)
        {
            Sample();
            nextSample = Time.unscaledTime + sampleInterval;
        }
    }

    // Slowest frame since the last sample: on a server this shows load spikes
    // that the average fps hides.
    private float maxFrameTime;

    // A headless server has no screen, so it prints a short summary to its log.
    private const float ConsoleSummaryInterval = 10f;
    private float nextConsoleSummary;

    private void Sample()
    {
        float fps = frameTime > 0f ? frames / frameTime : 0f;
        float maxFrameMs = maxFrameTime * 1000f;
        frames = 0;
        frameTime = 0f;
        maxFrameTime = 0f;

        lines.Clear();

        NetworkManager nm = NetworkManager.Singleton;

        if (nm == null || !nm.IsListening)
            return;

        string role = nm.IsHost ? "Host" : nm.IsServer ? "Server" : "Client";
        UnityTransport transport = nm.NetworkConfig.NetworkTransport as UnityTransport;

        // Ping: a client measures to the host, the host to every client.
        float rttSum = 0f;
        int rttCount = 0;
        List<string> pingLines = new List<string>();

        if (transport != null)
        {
            if (nm.IsServer)
            {
                foreach (ulong id in nm.ConnectedClientsIds)
                {
                    if (id == NetworkManager.ServerClientId)
                        continue;

                    ulong rtt = transport.GetCurrentRtt(id);
                    rttSum += rtt;
                    rttCount++;
                    pingLines.Add("  client " + id + ": " + rtt + " ms");
                }
            }
            else if (nm.IsConnectedClient)
            {
                ulong rtt = transport.GetCurrentRtt(NetworkManager.ServerClientId);
                rttSum += rtt;
                rttCount++;
            }
        }

        float avgRtt = rttCount > 0 ? rttSum / rttCount : 0f;

        // How far other players lag "behind" because of interpolation.
        float interpMs = NetworkTransform.GetTickLatencyInSeconds() * 1000f;

        // udp = plain UDP, ws = WebSocket (TCP), wss = WebSocket with TLS (through Cloudflare).
        string transportName = transport == null ? "-"
            : transport.UseWebSockets ? (transport.UseEncryption ? "wss" : "ws")
            : "udp";

        lines.Add(role + "   " + Mathf.RoundToInt(fps) + " fps");
        lines.Add("Transport: " + transportName);
        lines.Add("Ping (RTT): " + (rttCount > 0 ? Mathf.RoundToInt(avgRtt) + " ms" : "-"));
        lines.AddRange(pingLines);
        lines.Add("Players: " + NetworkPlayer.SpawnedCount);
        lines.Add("Tick rate: " + nm.NetworkConfig.TickRate + " Hz");
        lines.Add("Interpolation: " + Mathf.RoundToInt(interpMs) + " ms");

        foreach (System.Func<string> extra in ExtraLines)
        {
            string line = extra();

            if (!string.IsNullOrEmpty(line))
                lines.Add(line);
        }

        if (csv != null)
        {
            lines.Add("REC (F5 to stop)");

            csv.WriteLine(string.Join(",",
                (Time.unscaledTime - csvStartTime).ToString("F2", CultureInfo.InvariantCulture),
                role,
                transportName,
                fps.ToString("F1", CultureInfo.InvariantCulture),
                maxFrameMs.ToString("F1", CultureInfo.InvariantCulture),
                avgRtt.ToString("F1", CultureInfo.InvariantCulture),
                NetworkPlayer.SpawnedCount.ToString(CultureInfo.InvariantCulture),
                interpMs.ToString("F1", CultureInfo.InvariantCulture),
                LagSimulator.Current.ExtraRttMs.ToString(CultureInfo.InvariantCulture),
                LagSimulator.Current.LossPercent.ToString(CultureInfo.InvariantCulture),
                LagCompensation.Enabled ? "1" : "0"));
        }

        if (Application.isBatchMode && Time.unscaledTime >= nextConsoleSummary)
        {
            nextConsoleSummary = Time.unscaledTime + ConsoleSummaryInterval;

            Debug.Log("[stats] players " + NetworkPlayer.SpawnedCount +
                      ", " + Mathf.RoundToInt(fps) + " fps" +
                      ", max frame " + maxFrameMs.ToString("F1", CultureInfo.InvariantCulture) + " ms" +
                      ", avg ping " + (rttCount > 0 ? Mathf.RoundToInt(avgRtt) + " ms" : "-"));
        }
    }

    private void ToggleRecording()
    {
        if (csv != null)
        {
            StopRecording();
            return;
        }

        StartRecording(Application.persistentDataPath);
    }

    // Also called by a dedicated server on startup, so it measures the whole time it runs.
    public void StartRecording(string folder)
    {
        if (csv != null)
            return;

        string role = "offline";
        NetworkManager nm = NetworkManager.Singleton;

        if (nm != null && nm.IsListening)
            role = nm.IsHost ? "host" : nm.IsServer ? "server" : "client";

        Directory.CreateDirectory(folder);

        csvPath = Path.Combine(
            folder,
            "netstats_" + role + "_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");

        // Write every line straight away: a server is usually stopped with a kill,
        // and then everything still in the buffer would be lost.
        csv = new StreamWriter(csvPath) { AutoFlush = true };
        csv.WriteLine("time_s,role,transport,fps,max_frame_ms,rtt_ms,players,interp_ms,sim_rtt_ms,sim_loss_pct,lag_comp");
        csvStartTime = Time.unscaledTime;

        Debug.Log("Netstats recording started: " + csvPath);
    }

    private void StopRecording()
    {
        if (csv == null)
            return;

        csv.Close();
        csv = null;

        Debug.Log("Netstats saved: " + csvPath);
    }

    private void OnDestroy()
    {
        StopRecording();
    }

    // Bottom of the overlay (in GUI units), so the kill feed can go below it.
    public static float Bottom { get; private set; }

    private void OnGUI()
    {
        if (!GameSettings.ShowNetStats || lines.Count == 0)
        {
            Bottom = 0f;
            return;
        }

        float scale = Screen.height / 540f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

        // Height from the real line height, otherwise the last line gets cut off.
        GUIStyle label = GUI.skin.label;
        float lineHeight = label.CalcHeight(new GUIContent("Ag"), 200f) + label.margin.vertical;

        float width = 200f;
        float height = GUI.skin.box.padding.vertical + lines.Count * lineHeight + 4f;
        float x = Screen.width / scale - width - 10f;

        Bottom = 10f + height;

        GUILayout.BeginArea(new Rect(x, 10f, width, height), GUI.skin.box);

        foreach (string line in lines)
        {
            GUILayout.Label(line);
        }

        GUILayout.EndArea();
    }
}
