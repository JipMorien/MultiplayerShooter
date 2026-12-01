using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

// Simpel menu om te hosten of te joinen. Zit naast de NetworkManager.
// Later vervangen door het echte lobbyscherm.
public class ConnectionMenu : MonoBehaviour
{
    [SerializeField] private string address = "127.0.0.1";
    [SerializeField] private ushort port = 7777;

    private void OnGUI()
    {
        NetworkManager networkManager = NetworkManager.Singleton;

        if (networkManager == null)
            return;

        // Groter maken op hoge resoluties.
        float scale = Screen.height / 540f;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

        GUILayout.BeginArea(new Rect(10f, 10f, 220f, 200f));

        if (networkManager.IsServer)
        {
            GUILayout.Label("Host op poort " + port);
        }
        else if (networkManager.IsClient)
        {
            GUILayout.Label(
                networkManager.IsConnectedClient
                    ? "Verbonden met " + address
                    : "Verbinden met " + address + "..."
            );
        }
        else
        {
            GUILayout.Label("Listen server prototype");
            GUILayout.Label("Host IP:");
            address = GUILayout.TextField(address);

            if (GUILayout.Button("Host"))
            {
                // Luister op alle netwerkkaarten zodat andere pc's kunnen joinen.
                GetTransport(networkManager)
                    .SetConnectionData("127.0.0.1", port, "0.0.0.0");

                networkManager.StartHost();
            }

            if (GUILayout.Button("Join"))
            {
                GetTransport(networkManager)
                    .SetConnectionData(address, port);

                networkManager.StartClient();
            }
        }

        GUILayout.EndArea();
    }

    private UnityTransport GetTransport(NetworkManager networkManager)
    {
        return networkManager.GetComponent<UnityTransport>();
    }
}
