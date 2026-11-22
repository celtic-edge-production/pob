using Unity.Netcode.Components;

namespace PirateBomb
{
    /// <summary>NetworkTransform dont l'autorité est le propriétaire (mouvement réactif côté joueur).</summary>
    public class OwnerNetworkTransform : NetworkTransform
    {
        protected override bool OnIsServerAuthoritative() => false;
    }
}
