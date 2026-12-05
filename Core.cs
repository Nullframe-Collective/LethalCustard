using MelonLoader;

[assembly: MelonInfo(typeof(LethalCustard.Core), "LethalCustard", "0.1.0", "Nullframe Collective")]
[assembly: MelonGame("ZeoWorks", "Slendytubbies 3")]
[assembly: MelonAdditionalDependencies("CustomGameModesFramework")]
[assembly: MelonColor(255, 240, 200, 80)]

namespace LethalCustard;

public sealed class Core : MelonMod
{
    public override void OnInitializeMelon()
    {
        LoggerInstance.Msg("Initialized. Lethal Custard is ready.");
    }

    public override void OnUpdate()
    {
        try
        {
            LethalCustardMode.Current?.Update();
        }
        catch (Exception exception)
        {
            LoggerInstance.Error("Update: " + exception);
        }
    }

    public override void OnGUI()
    {
        try
        {
            LethalVeil.Draw();
        }
        catch (Exception exception)
        {
            LoggerInstance.Error("OnGUI: " + exception);
        }
    }

    public override void OnLateUpdate()
    {
        try
        {
            LethalCustardMode.Current?.LateUpdate();
        }
        catch (Exception exception)
        {
            LoggerInstance.Error("LateUpdate: " + exception);
        }
    }
}
