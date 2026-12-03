#if HAS_INTEROP
using System;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using Il2CppRogue;
using Il2CppRogue.NPC.NurseNPC;
using Il2CppRogue.NPC.NurseNPC.Procedures;
using Il2CppSTS.Map;
using T2TOnline.Core.Campaign;
using T2TOnline.Plugin.Diagnostics;
using T2TOnline.Plugin.Native;

namespace T2TOnline.Plugin.Campaign.Menus;

/// <summary>
/// The Nurse's card descriptions (the game's static <c>NurseProcedureScreen.GetCardDescription(Nullable&lt;Procedure&gt;,
/// Talent, Nullable&lt;InjuryType&gt;, int)</c>) and its event's injury offer. Both <c>Nullable</c>s are 8-byte
/// structs: the interop's wrapper passes the inside of a boxed <c>Nullable</c>, which IL2CPP boxes as the bare enum, so the
/// method is called through <c>il2cpp_runtime_invoke</c> with buffers of the mod's own: each
/// <c>Nullable</c> its 8 bytes {hasValue, 3 bytes of padding, the value} (verified in the game's code: the method reads the flag
/// from the low byte and the value from the next 4 of its register argument), the talent its object's pointer, the games a pointer
/// to an int.
/// </summary>
internal static class NurseCards
{
    // A Nullable<enum>: the flag, then the value 4 bytes on (verified in the game's code: GetCardDescription; the state's own Nullable fields sit 4 bytes apart).
    private const int NullableValueOffset = 4;

    private static IntPtr _method;
    private static bool _looked;
    private static int _offerOffset = -1;
    private static bool _offerLooked;

    /// <summary>The card's description in this PC's language, or null when the method isn't there or throws.</summary>
    public static string? Describe(int? procedure, Talent? talent, int? injury, int injuryGames)
    {
        IntPtr method = Method();
        if (method == IntPtr.Zero)
        {
            return null;
        }

        // Three buffers in one: the procedure's Nullable (0), the injury's (8), the games (16).
        IntPtr buffers = Marshal.AllocHGlobal(24);
        try
        {
            Marshal.WriteInt64(buffers, 0);
            Marshal.WriteInt64(buffers, 8, 0);
            Marshal.WriteInt64(buffers, 16, 0);
            if (procedure is int p)
            {
                Marshal.WriteByte(buffers, 0, 1);
                Marshal.WriteInt32(buffers, NullableValueOffset, p);
            }

            if (injury is int i)
            {
                Marshal.WriteByte(buffers, 8, 1);
                Marshal.WriteInt32(buffers, 8 + NullableValueOffset, i);
            }

            Marshal.WriteInt32(buffers, 16, injuryGames);
            nint[] args = { buffers, talent?.Pointer ?? IntPtr.Zero, buffers + 8, buffers + 16 };
            nint result = Il2CppApi.RuntimeInvoke(method, IntPtr.Zero, args, out nint exception);
            GC.KeepAlive(talent);
            return exception != IntPtr.Zero || result == IntPtr.Zero ? null : IL2CPP.Il2CppStringToManaged(result);
        }
        finally
        {
            Marshal.FreeHGlobal(buffers);
        }
    }

    /// <summary>
    /// Host: the Nurse event's injury offer (its roster's <c>InjuryOfferType</c>, read in place: the interop's getter misreads the boxed
    /// <c>Nullable</c>, and <c>InjuryOfferGames</c>), or null when it has no roster or the field isn't found.
    /// </summary>
    public static NurseOffer? Offer(EventNode node)
    {
        NurseProcedureRoster? roster = node.TryCast<NurseEvent>()?._roster;
        int offset = OfferOffset();
        if (roster == null || offset < 0)
        {
            return null;
        }

        int? injury = Marshal.ReadByte(roster.Pointer, offset) != 0 ? Marshal.ReadInt32(roster.Pointer, offset + NullableValueOffset) : null;
        return new NurseOffer(injury, roster.InjuryOfferGames);
    }

    /// <summary>The method (looked up once by name and parameter count; one overload in this build), or zero (logged once).</summary>
    private static IntPtr Method()
    {
        if (!_looked)
        {
            _looked = true;
            IntPtr type = Il2CppClassPointerStore<NurseProcedureScreen>.NativeClassPtr;
            _method = type == IntPtr.Zero ? IntPtr.Zero : IL2CPP.il2cpp_class_get_method_from_name(type, "GetCardDescription", 4);
            if (_method == IntPtr.Zero)
            {
                ModLog.Warn("Menus: the Nurse's card description method wasn't found in this game; a friend's Nurse cards show the host's texts.");
            }
        }

        return _method;
    }

    /// <summary>The roster's injury offer field's offset (from the game's class, inside the object), or -1 (logged once).</summary>
    private static int OfferOffset()
    {
        if (!_offerLooked)
        {
            _offerLooked = true;
            IntPtr type = Il2CppClassPointerStore<NurseProcedureRoster>.NativeClassPtr;
            IntPtr field = type == IntPtr.Zero ? IntPtr.Zero : IL2CPP.GetIl2CppField(type, "InjuryOfferType");
            int offset = field == IntPtr.Zero ? -1 : (int)IL2CPP.il2cpp_field_get_offset(field);

            // Past the object header, its 8 bytes inside the roster (verified in the game's code).
            _offerOffset = offset is >= 0x10 and <= 0x200 ? offset : -1;
            if (_offerOffset < 0)
            {
                ModLog.Warn($"Menus: the Nurse roster's injury offer field wasn't found in this game (offset {offset}); its injury cards go to friends in the host's language.");
            }
        }

        return _offerOffset;
    }
}
#endif
