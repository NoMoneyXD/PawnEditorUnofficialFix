using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace PawnEditorUnofficialFix
{
    public static partial class UnofficialFixPatches
    {
        /// <summary>
        /// Pawn Editor can give a pawn an Ideology role (Precept_RoleSingle) while that pawn has
        /// no faction, or the pawn can become factionless after already holding a role. Changing
        /// that pawn's faction calls Pawn.SetFaction -> Ideo.Notify_MemberChangedFaction ->
        /// Precept_RoleSingle.Notify_MemberChangedFaction. Vanilla 1.7 evaluates
        /// `oldFaction.IsPlayer` without checking oldFaction for null, so the notification throws
        /// NullReferenceException. The exception escapes Pawn.SetFaction before Pawn Editor's
        /// faction-change lambda can assign selectedFaction and call DoRecache, leaving the editor
        /// on No Faction until the player picks the faction a second time.
        ///
        /// Precept.Notify_MemberChangedFaction is empty, and a role is only unassigned when the
        /// old faction is the player faction. When oldFaction is null neither branch should do
        /// anything, so skip the original method for that case and let SetFaction finish.
        /// </summary>
        private static void InstallPreceptRoleNullOldFactionFix(Harmony harmony)
        {
            MethodInfo notify = AccessTools.Method(typeof(Precept_RoleSingle),
                nameof(Precept_RoleSingle.Notify_MemberChangedFaction));
            MethodInfo prefix = typeof(UnofficialFixPatches)
                .GetMethod(nameof(PreceptRoleSingleMemberChangedFactionPrefix),
                    BindingFlags.NonPublic | BindingFlags.Static);
            if (notify == null || prefix == null)
                throw new MissingMethodException(typeof(Precept_RoleSingle).FullName,
                    "Notify_MemberChangedFaction/PreceptRoleSingleMemberChangedFactionPrefix");

            harmony.Patch(notify, prefix: new HarmonyMethod(prefix));
            Log.Message("[Pawn Editor Unofficial Fix] Installed the null oldFaction guard on " +
                        typeof(Precept_RoleSingle).FullName + ".Notify_MemberChangedFaction");
        }

        /// <summary>
        /// __1 is the original oldFaction argument (Pawn p, Faction oldFaction, Faction newFaction).
        /// Only skip the vanilla method for a null old faction; non-null factions still take the
        /// original path, including unassigning the role when the pawn leaves the player faction.
        /// </summary>
        private static bool PreceptRoleSingleMemberChangedFactionPrefix(Faction __1)
        {
            try
            {
                return __1 != null;
            }
            catch (Exception ex)
            {
                Log.ErrorOnce("[Pawn Editor Unofficial Fix] Failed to check the old faction of an " +
                              "Ideology role holder: " + ex, 0x5448000D);
                return false;
            }
        }
    }
}
