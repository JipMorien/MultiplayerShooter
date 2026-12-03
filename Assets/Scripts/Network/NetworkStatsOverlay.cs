using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.InputSystem;

// Netwerkstatistieken rechtsboven in beeld (F3 aan/uit).
// F5 start/stopt een CSV-opname, zodat elke hostingarchitectuur
// op precies dezelfde manier gemeten kan worden.
// Wordt automatisch toegevoegd door ConnectionMenu.
public class NetworkStatsOverlay : MonoBehaviour
{
    [SerializeField] private bool visible = true;
    [SerializeField] private float sampleInterval = 0.5f;

    // Andere systemen (lag compensation, simulator) kunnen hier een regel aan toevoegen.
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
                visible = !visible;

            if (keyboard.f5Key.wasPressedThisFrame)
                ToggleRecording();
        }

        frames++;
        frameTime += Time.unscaledDeltaTime;

        if (Time.unscaledTime >= nextSample)
        {
            Sample();
            nextSample = Time.unscaledTime + sampleInterval;
        }
    }

    private void Sample()
    {
        float fps = frameTime > 0f ? frames / frameTime : 0f;
        frames = 0;
        frameTime = 0f;

        lines.Clear();

        NetworkManager nm = NetworkManager.Singleton;

        if (nm == null || !nm.IsListening)
            return;

        string role = nm.IsHost ? "Host" : nm.IsServer ? "Server" : "Client";
        UnityTransport transport = nm.NetworkConfig.NetworkTransport as UnityTransport;

        // Ping: een client meet naar de host, de host naar elke client.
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

        // Hoe ver andere spelers "achter" lopen door interpolatie.
        float interpMs = NetworkTransform.GetTickLatencyInSeconds() * 1000f;

        lines.Add(role + "   " + Mathf.RoundToInt(fps) + " fps");
        lines.Add("Ping (RTT): " + (rttCount > 0 ? Mathf.RoundToInt(avgRtt) + " ms" : "-"));
        lines.AddRange(pingLines);
        lines.Add("Spelers: " + NetworkPlayer.SpawnedCount);
        lines.Add("Tick rate: " + nm.NetworkConfig.TickRate + " Hz");
        lines.Add("Interpolatie: " + Mathf.RoundToInt(interpMs) + " ms");

        foreach (System.Func<string> extra in ExtraLines)
        {
            string line = extra();

            if (!string.IsNullOrEmpty(line))
                lines.Add(line);
        }

        if (csv != null)
        {
            lines.Add("REC (F5 om te stoppen)");

            csv.WriteLine(string.Join(",",
                (Time.unscaledTime - csvStartTime).ToString("F2", CultureInfo.InvariantCulture),
                role,
                fps.ToString("F1", CultureInfo.InvariantCulture),
                avgRtt.ToString("F1", CultureInfo.InvariantCulture),
                NetworkPlayer.SpawnedCount.ToString(CultureInfo.InvariantCulture),
                interpMs.ToString("F1", CultureInfo.InvariantCulture),
                LagSimulator.Current.ExtraRttMs.ToString(CultureInfo.InvariantCulture),
                LagSimulator.Current.LossPercent.ToString(CultureInfo.InvariantCulture),
                LagCompensation.Enabled ? "1" : "0"));
        }
    }

    private void ToggleRecording()
    {
        if (csv != null)
        {
            StopRecording();
            return;
        }

        string role = "offline";
        NetworkManager nm = NetworkManager.Singleton;

        if (nm != null && nm.IsListening)
            role = nm.IsHost ? "host" : nm.IsServer ? "server" : "client";

        csvPath = Path.Combine(
            Application.persistentDataPath,
            "netstats_" + role + "_" + System.DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");

        csv = new StreamWriter(csvPath);
        csv.WriteLine("time_s,role,fps,rtt_ms,players,interp_ms,sim_rtt_ms,sim_loss_pct,lag_comp");
        csvStartTime = Time.unscaledTime;

        Debug.Log("Netstats opname gestart: " + csvPath);
    }

    private void StopRecording()
    {
        if (csv == null)
            return;

        csv.Close();
        csv = null;

        Debug.Log("Netstats opgeslagen: " + csvPath);
    }

    private void OnDestroy()
    {
        StopRecording();
    }

    // Onderkant van het overlay (in GUI-eenheden), zodat de kill feed eronder kan.
    public static float Bottom { get; private set; }

    private void OnGUI()
    {
        if (!visible || lines.Count == 0)
        {
            Bottom = 0f;
            return;
        }

        float scale = Screen.height / 540f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

        // Hoogte uit de echte regelhoogte, anders valt de laatste regel eraf.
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
