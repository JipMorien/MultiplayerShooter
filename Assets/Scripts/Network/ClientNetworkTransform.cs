using Unity.Netcode.Components;

// NetworkTransform waarbij de eigenaar (de speler zelf) zijn positie bepaalt.
// Standaard is de server de baas over de positie; dan zou elke beweging
// eerst langs de host moeten en voelt movement traag aan.
public class ClientNetworkTransform : NetworkTransform
{
    protected override bool OnIsServerAuthoritative()
    {
        return false;
    }
}
