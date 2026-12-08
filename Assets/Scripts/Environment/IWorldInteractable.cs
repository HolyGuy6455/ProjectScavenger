using UnityEngine;

namespace Scavenger.Environment
{
    public interface IWorldInteractable
    {
        bool IsInteractableActive { get; }
        bool CanInteract { get; }
        string GetInteractPrompt();
        Sprite GetInteractIcon();
        bool IsWithinInteractRange(Vector3 playerPosition, float defaultRadius);
        ulong GetInteractSortId();
        bool TryInteract();
    }
}
