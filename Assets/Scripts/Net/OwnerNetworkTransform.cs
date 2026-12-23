using Unity.Netcode.Components;

namespace PanicOnBoard
{
    /// <summary>NetworkTransform with owner authority (responsive movement on the player's side).</summary>
    public class OwnerNetworkTransform : NetworkTransform
    {
        protected override bool OnIsServerAuthoritative() => false;
    }
}
