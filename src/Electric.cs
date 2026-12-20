using System.Runtime.CompilerServices;
using KeyValue.Runtime;
using Model;

namespace RealisticFuelUse
{
    // Is this locomotive one the mod Electrification runs as an electric? That mod marks the car: the key "ashenmare.electrification.e" on the car's own
    // KeyValueObject holds a non-empty string (its profile id, e.g. "ef1"). Absent, null, empty or any other kind of value means no. The contract is the key and nothing
    // else: neither mod references the other's assembly. An electric is no engine of ours (no diesel charge, no auto start-stop, no Engine tab, no stand fill, no feed
    // row), the way a slug is none; its air and handling stay as a working locomotive's.
    // Read every time, never kept: Electrification can mark and clear a car while the world runs, and the read is one dictionary lookup that allocates nothing
    // (Value is a readonly struct; a string value hands back the string it holds).
    // Car.KeyValueObject indexer returns a Value (Value.Null() for an absent key); Value is a readonly struct
    // with Type and, for ValueType.String, StringValue the stored string. Electrification: Fleet.Key, Value.String(profileId).
    // Breaks if wrong: a locomotive Electrification runs is charged diesel and auto stopped again.
    internal static class Electric
    {
        internal const string Key = "ashenmare.electrification.e";

        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static bool Is(Car car)
        {
            if ((object)car == null) return false;
            try
            {
                KeyValueObject kv = car.KeyValueObject;
                if ((object)kv == null) return false;
                Value v = kv[Key];
                return v.Type == ValueType.String && v.StringValue.Length > 0;
            }
            catch (System.Exception) { return false; }
        }
    }
}
