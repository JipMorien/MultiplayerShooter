using Unity.Collections;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Utilities;

// Simuleert een slechte verbinding (extra ping, jitter, pakketverlies),
// zodat je op een lokaal netwerk kunt meten hoe het spel zich gedraagt
// bij internet-omstandigheden. Kies een preset in het menu voor je host/joint.
//
// De ingebouwde simulator van Unity Transport werkt in deze versie niet meer
// zonder het Multiplayer Tools package, dus we bouwen de driver zelf,
// met de standaard instellingen plus de simulator-stap.
public class LagSimulator : INetworkStreamDriverConstructor
{
    public struct Preset
    {
        public string Name;
        public int ExtraRttMs;   // extra ping heen en terug
        public int JitterMs;     // willekeurige variatie per pakket
        public int LossPercent;  // kans dat een pakket wegvalt, per richting

        public Preset(string name, int extraRttMs, int jitterMs, int lossPercent)
        {
            Name = name;
            ExtraRttMs = extraRttMs;
            JitterMs = jitterMs;
            LossPercent = lossPercent;
        }
    }

    public static readonly Preset[] Presets =
    {
        new Preset("Uit", 0, 0, 0),
        new Preset("Goed (50 ms)", 50, 5, 0),
        new Preset("Matig (100 ms, 1%)", 100, 10, 1),
        new Preset("Slecht (200 ms, 5%)", 200, 30, 5),
        new Preset("Heel slecht (350 ms, 10%)", 350, 60, 10),
    };

    public static int PresetIndex { get; private set; }

    public static Preset Current => Presets[PresetIndex];

    public static void SetPreset(int index)
    {
        PresetIndex = (index % Presets.Length + Presets.Length) % Presets.Length;
    }

    // Moet aangeroepen worden vlak voor StartHost/StartClient.
    public static void Apply()
    {
        UnityTransport.s_DriverConstructor = PresetIndex == 0 ? null : new LagSimulator();
    }

    public static string StatusLine()
    {
        Unity.Netcode.NetworkManager nm = Unity.Netcode.NetworkManager.Singleton;

        if (PresetIndex == 0 || nm == null || !nm.IsListening)
            return null;

        return "Simulator: " + Current.Name;
    }

    public void CreateDriver(
        UnityTransport transport,
        out NetworkDriver driver,
        out NetworkPipeline unreliableFragmentedPipeline,
        out NetworkPipeline unreliableSequencedFragmentedPipeline,
        out NetworkPipeline reliableSequencedPipeline)
    {
        Preset preset = Current;
        NetworkSettings settings = transport.GetDefaultNetworkSettings();

        // De vertraging geldt voor zowel verzenden als ontvangen,
        // dus de helft per richting geeft de gekozen extra ping.
        settings.WithSimulatorStageParameters(
            maxPacketCount: 1000,
            mode: ApplyMode.AllPackets,
            packetDelayMs: preset.ExtraRttMs / 2,
            packetJitterMs: preset.JitterMs / 2,
            packetDropPercentage: preset.LossPercent,
            randomSeed: (uint)System.Environment.TickCount);

        driver = NetworkDriver.Create(new UDPNetworkInterface(), settings);

        transport.GetDefaultPipelineConfigurations(
            ref driver,
            out NativeArray<NetworkPipelineStageId> unreliableFragmented,
            out NativeArray<NetworkPipelineStageId> unreliableSequencedFragmented,
            out NativeArray<NetworkPipelineStageId> reliableSequenced);

        unreliableFragmentedPipeline = driver.CreatePipeline(WithSimulator(unreliableFragmented));
        unreliableSequencedFragmentedPipeline = driver.CreatePipeline(WithSimulator(unreliableSequencedFragmented));
        reliableSequencedPipeline = driver.CreatePipeline(WithSimulator(reliableSequenced));
    }

    // Simulator achteraan elke pipeline, net als Unity het zelf doet.
    private static NativeArray<NetworkPipelineStageId> WithSimulator(NativeArray<NetworkPipelineStageId> stages)
    {
        NativeArray<NetworkPipelineStageId> result =
            new NativeArray<NetworkPipelineStageId>(stages.Length + 1, Allocator.Temp);

        NativeArray<NetworkPipelineStageId>.Copy(stages, result, stages.Length);
        result[stages.Length] = NetworkPipelineStageId.Get<SimulatorPipelineStage>();

        return result;
    }
}
