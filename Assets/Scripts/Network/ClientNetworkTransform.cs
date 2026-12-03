using Unity.Netcode.Components;

// NetworkTransform where the owner (the player itself) decides its position.
// By default the server owns the position; then every movement would
// have to go through the host first and movement feels sluggish.
public class ClientNetworkTransform : NetworkTransform
{
    protected override bool OnIsServerAuthoritative()
    {
        return false;
    }
}
