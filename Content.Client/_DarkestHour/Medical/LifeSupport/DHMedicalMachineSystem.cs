using Content.Shared._DarkestHour.Medical.LifeSupport;

namespace Content.Client._DarkestHour.Medical.LifeSupport;

/// <summary>Клиент: только drag/drop UX; подключение делает сервер.</summary>
public sealed class DHMedicalMachineSystem : SharedDHMedicalMachineSystem
{
    protected override void TryAttach(Entity<DHMedicalMachineComponent> machine, EntityUid user, EntityUid target)
    {
        // Предсказание не делаем — состояние аппарата не сетевое.
    }

    protected override void TryAttachNearest(Entity<DHMedicalMachineComponent> machine, EntityUid user)
    {
    }

    protected override void TryDetach(Entity<DHMedicalMachineComponent> machine, EntityUid? user)
    {
    }
}
