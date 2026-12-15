// =====================================================================
// ENF OcsFFT — Core / Lab / Domain / Ids.cs
// ---------------------------------------------------------------------
// Stable identity for the Circuit Laboratory.
//
// Architecture Law 1: there is exactly ONE CircuitGraph, and no view may
// invent an edge. That law is only real if identity is real, so every
// referenceable object gets a strongly-typed id instead of a bare string:
//
//     NetId netA = graph.NetOf(pinX);      // compiles
//     string s   = graph.NetOf(pinX);      // does not compile
//
// A plain `string` for every id is how a repository ends up passing a part
// number where a net was expected and finding out three layers later. These
// wrappers cost one string each and remove that whole class of defect.
//
// Ids are NEVER array indices (handbook D3): a state snapshot keyed by index
// silently loads the wrong value when a model's state array is re-ordered.
//
// Handbook: §3.3 (one source of truth), §4.1 (definition vs instance).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    /// <summary>Equality over an ordinal string, shared by every id type so
    /// that a case difference in an id is a different id (it always is: ids
    /// are generated, never typed by a user).</summary>
    internal static class IdText
    {
        internal static bool Same(string a, string b)
        {
            return string.Equals(a, b, StringComparison.Ordinal);
        }

        internal static int Hash(string a)
        {
            return string.IsNullOrEmpty(a) ? 0 : a.GetHashCode();
        }

        internal static void RequireText(string value, string name)
        {
            if (string.IsNullOrEmpty(value))
                throw new ArgumentException(name + " must be a non-empty id.", name);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                // Ids travel through JSON keys, log lines and file names. A
                // space, a quote or a control character makes at least one of
                // those ambiguous, so the alphabet is closed at construction
                // rather than escaped at every use.
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')
                          || (c >= '0' && c <= '9')
                          || c == '.' || c == '_' || c == '-' || c == '$';
                if (!ok)
                    throw new ArgumentException(
                        name + " contains '" + c + "'; ids allow only letters, digits, "
                        + "'.', '_', '-' and '$'.", name);
            }
        }
    }

    /// <summary>A library component definition, e.g. "resistor.metal-film.1k".
    /// Shared by every instance of that part.</summary>
    public readonly struct ComponentDefinitionId : IEquatable<ComponentDefinitionId>
    {
        public readonly string Value;
        public ComponentDefinitionId(string value)
        {
            IdText.RequireText(value, "definitionId");
            Value = value;
        }

        public bool IsEmpty { get { return string.IsNullOrEmpty(Value); } }
        public bool Equals(ComponentDefinitionId other) { return IdText.Same(Value, other.Value); }
        public override bool Equals(object obj) { return obj is ComponentDefinitionId && Equals((ComponentDefinitionId)obj); }
        public override int GetHashCode() { return IdText.Hash(Value); }
        public override string ToString() { return Value ?? ""; }
        public static bool operator ==(ComponentDefinitionId a, ComponentDefinitionId b) { return a.Equals(b); }
        public static bool operator !=(ComponentDefinitionId a, ComponentDefinitionId b) { return !a.Equals(b); }
    }

    /// <summary>One placement of a definition in a project, e.g. "r3".</summary>
    public readonly struct ComponentInstanceId : IEquatable<ComponentInstanceId>
    {
        public readonly string Value;
        public ComponentInstanceId(string value)
        {
            IdText.RequireText(value, "instanceId");
            Value = value;
        }

        public bool IsEmpty { get { return string.IsNullOrEmpty(Value); } }
        public bool Equals(ComponentInstanceId other) { return IdText.Same(Value, other.Value); }
        public override bool Equals(object obj) { return obj is ComponentInstanceId && Equals((ComponentInstanceId)obj); }
        public override int GetHashCode() { return IdText.Hash(Value); }
        public override string ToString() { return Value ?? ""; }
        public static bool operator ==(ComponentInstanceId a, ComponentInstanceId b) { return a.Equals(b); }
        public static bool operator !=(ComponentInstanceId a, ComponentInstanceId b) { return !a.Equals(b); }
    }

    /// <summary>A pin on an instance: "r3.1". The only thing an edge may name.</summary>
    public readonly struct PinId : IEquatable<PinId>
    {
        public readonly string Value;
        public PinId(string value)
        {
            IdText.RequireText(value, "pinId");
            Value = value;
        }

        public bool IsEmpty { get { return string.IsNullOrEmpty(Value); } }
        public bool Equals(PinId other) { return IdText.Same(Value, other.Value); }
        public static bool operator ==(PinId left, PinId right) { return left.Equals(right); }
        public static bool operator !=(PinId left, PinId right) { return !left.Equals(right); }
        public override bool Equals(object obj) { return obj is PinId && Equals((PinId)obj); }
        public override int GetHashCode() { return IdText.Hash(Value); }
        public override string ToString() { return Value ?? ""; }

        // Keep legacy simple-owner IDs unchanged. Encode complex owner segments
        // explicitly so dots in an owner cannot be confused with dots in a pin.
        private const string EncodedOwnerPrefix="$pin$";
        /// <summary>Builds a reversible owner/pin identity, including dotted owners and pins.</summary>
        public static PinId Of(ComponentInstanceId instance, string pin)
        {
            if (instance.IsEmpty) throw new ArgumentException("instance is empty.", "instance");
            if (string.IsNullOrEmpty(pin)) throw new ArgumentException("pin is empty.", "pin");
            string owner=instance.Value;
            if(owner.IndexOf('.')>=0||owner.StartsWith(EncodedOwnerPrefix,StringComparison.Ordinal))
                owner=EncodedOwnerPrefix+owner.Replace("$","$s").Replace(".","$d");
            return new PinId(owner + "." + EncodePinName(pin));
        }

        // Electrical terminal labels (e.g. IN+, IN-) are not identifier text.
        // Escape the whole name when necessary; preserve existing simple IDs.
        private const string EncodedPinPrefix="$name$";
        private static string EncodePinName(string pin)
        {
            bool encode=pin.StartsWith(EncodedPinPrefix,StringComparison.Ordinal);
            foreach(char c in pin)
                if(!((c>='a'&&c<='z')||(c>='A'&&c<='Z')||(c>='0'&&c<='9')
                    ||c=='.'||c=='_'||c=='-'||c=='$')) encode=true;
            if(!encode) return pin;
            var text=new System.Text.StringBuilder(EncodedPinPrefix);
            foreach(char c in pin) text.Append(((int)c).ToString("X4",System.Globalization.CultureInfo.InvariantCulture));
            return text.ToString();
        }
        private static string DecodePinName(string text)
        {
            if(!text.StartsWith(EncodedPinPrefix,StringComparison.Ordinal)) return text;
            string hex=text.Substring(EncodedPinPrefix.Length);
            if(hex.Length==0||hex.Length%4!=0) throw new ArgumentException("Malformed encoded terminal name.");
            var result=new System.Text.StringBuilder();
            for(int i=0;i<hex.Length;i+=4)
                result.Append((char)ushort.Parse(hex.Substring(i,4),System.Globalization.NumberStyles.HexNumber,System.Globalization.CultureInfo.InvariantCulture));
            return result.ToString();
        }

        /// <summary>The owning instance, or empty when the text is malformed.</summary>
        public ComponentInstanceId Owner
        {
            get
            {
                if (string.IsNullOrEmpty(Value)) return default(ComponentInstanceId);
                int dot = Value.IndexOf('.');
                if (dot <= 0) return default(ComponentInstanceId);
                string owner=Value.Substring(0,dot);
                if(owner.StartsWith(EncodedOwnerPrefix,StringComparison.Ordinal))
                    owner=owner.Substring(EncodedOwnerPrefix.Length).Replace("$d",".").Replace("$s","$");
                return new ComponentInstanceId(owner);
            }
        }

        /// <summary>The pin name within the owner, or empty when malformed.</summary>
        public string PinName
        {
            get
            {
                if (string.IsNullOrEmpty(Value)) return "";
                int dot = Value.IndexOf('.');
                if (dot <= 0 || dot == Value.Length - 1) return "";
                return DecodePinName(Value.Substring(dot + 1));
            }
        }
    }

    /// <summary>An electrical node. Connectivity exists ONLY here.</summary>
    public readonly struct NetId : IEquatable<NetId>
    {
        public readonly string Value;
        public NetId(string value)
        {
            IdText.RequireText(value, "netId");
            Value = value;
        }

        public bool IsEmpty { get { return string.IsNullOrEmpty(Value); } }
        public bool Equals(NetId other) { return IdText.Same(Value, other.Value); }
        public override bool Equals(object obj) { return obj is NetId && Equals((NetId)obj); }
        public override int GetHashCode() { return IdText.Hash(Value); }
        public override string ToString() { return Value ?? ""; }
        public static bool operator ==(NetId a, NetId b) { return a.Equals(b); }
        public static bool operator !=(NetId a, NetId b) { return !a.Equals(b); }
    }

    /// <summary>A placed physical breadboard instance, e.g. "board.main".</summary>
    public readonly struct BoardId : IEquatable<BoardId>
    {
        public readonly string Value;
        public BoardId(string value)
        {
            IdText.RequireText(value, "boardId");
            Value = value;
        }

        public bool IsEmpty { get { return string.IsNullOrEmpty(Value); } }
        public bool Equals(BoardId other) { return IdText.Same(Value, other.Value); }
        public override bool Equals(object obj) { return obj is BoardId && Equals((BoardId)obj); }
        public override int GetHashCode() { return IdText.Hash(Value); }
        public override string ToString() { return Value ?? ""; }
        public static bool operator ==(BoardId a, BoardId b) { return a.Equals(b); }
        public static bool operator !=(BoardId a, BoardId b) { return !a.Equals(b); }
    }

    /// <summary>A measurement point in the project, e.g. "prb1".</summary>
    public readonly struct ProbeId : IEquatable<ProbeId>
    {
        public readonly string Value;
        public ProbeId(string value)
        {
            IdText.RequireText(value, "probeId");
            Value = value;
        }

        public bool IsEmpty { get { return string.IsNullOrEmpty(Value); } }
        public bool Equals(ProbeId other) { return IdText.Same(Value, other.Value); }
        public override bool Equals(object obj) { return obj is ProbeId && Equals((ProbeId)obj); }
        public override int GetHashCode() { return IdText.Hash(Value); }
        public override string ToString() { return Value ?? ""; }
        public static bool operator ==(ProbeId a, ProbeId b) { return a.Equals(b); }
        public static bool operator !=(ProbeId a, ProbeId b) { return !a.Equals(b); }
    }

    /// <summary>A piece of physics state inside one instance, e.g. "r3.Tj"
    /// (junction temperature) or "c1.da2" (dielectric-absorption branch 2).
    /// Snapshots are keyed by THIS, never by an array position.</summary>
    public readonly struct StateVariableId : IEquatable<StateVariableId>
    {
        public readonly string Value;
        public StateVariableId(string value)
        {
            IdText.RequireText(value, "stateVariableId");
            Value = value;
        }

        public bool IsEmpty { get { return string.IsNullOrEmpty(Value); } }
        public bool Equals(StateVariableId other) { return IdText.Same(Value, other.Value); }
        public override bool Equals(object obj) { return obj is StateVariableId && Equals((StateVariableId)obj); }
        public override int GetHashCode() { return IdText.Hash(Value); }
        public override string ToString() { return Value ?? ""; }
        public static bool operator ==(StateVariableId a, StateVariableId b) { return a.Equals(b); }
        public static bool operator !=(StateVariableId a, StateVariableId b) { return !a.Equals(b); }

        /// <summary>The owning instance, or empty when the text is malformed.
        /// Needed because a saved snapshot can outlive its component: the part
        /// was deleted after the state was written, and the loader must be able
        /// to say WHICH part is missing rather than blaming the snapshot.</summary>
        public ComponentInstanceId Owner
        {
            get
            {
                if (string.IsNullOrEmpty(Value)) return default(ComponentInstanceId);
                int dot = Value.LastIndexOf('.');
                if (dot <= 0) return default(ComponentInstanceId);
                return new ComponentInstanceId(Value.Substring(0,dot));
            }
        }

        /// <summary>The variable name within the owner ("Tj", "da2"), or empty
        /// when the text is malformed.</summary>
        public string Variable
        {
            get
            {
                if (string.IsNullOrEmpty(Value)) return "";
                int dot = Value.LastIndexOf('.');
                if (dot <= 0 || dot == Value.Length - 1) return "";
                return Value.Substring(dot + 1);
            }
        }

        /// <summary>Builds "instance.variable". Refuses a variable name that
        /// contains a dot so the id stays unambiguously splittable.</summary>
        public static StateVariableId Of(ComponentInstanceId instance, string variable)
        {
            if (instance.IsEmpty) throw new ArgumentException("instance is empty.", "instance");
            if (string.IsNullOrEmpty(variable)) throw new ArgumentException("variable is empty.", "variable");
            if (variable.IndexOf('.') >= 0)
                throw new ArgumentException("variable must not contain '.'; it is the id separator.", "variable");
            return new StateVariableId(instance.Value + "." + variable);
        }
    }

    /// <summary>Electrical meaning of a pin, used to find floating inputs and
    /// to refuse a shorted output (handbook §15).</summary>
    public enum PinElectricalType
    {
        Passive = 0,
        Input = 1,
        Output = 2,
        PowerInput = 3,
        Ground = 4,
        Bidirectional = 5,
        /// <summary>Open-drain / open-collector: may only pull down.</summary>
        OpenDrain = 6,
        /// <summary>Tri-state: may be high impedance (handbook §8.1).</summary>
        ThreeState = 7
    }

    /// <summary>One pin as the graph sees it. Deliberately does NOT carry a
    /// position: a coordinate is never connectivity.</summary>
    public sealed class PinDefinition
    {
        public string Name;
        public PinElectricalType Type;
        /// <summary>Optional display order; never an identity.</summary>
        public int Number;

        public PinDefinition() { }
        public PinDefinition(string name, PinElectricalType type, int number)
        {
            Name = name;
            Type = type;
            Number = number;
        }
    }

    /// <summary>Ordinal comparer for id structs, so they can key a dictionary
    /// without boxing.</summary>
    public sealed class PinIdComparer : IEqualityComparer<PinId>
    {
        public static readonly PinIdComparer Instance = new PinIdComparer();
        public bool Equals(PinId x, PinId y) { return x.Equals(y); }
        public int GetHashCode(PinId obj) { return obj.GetHashCode(); }
    }

    /// <summary>Ordinal comparer for net ids.</summary>
    public sealed class NetIdComparer : IEqualityComparer<NetId>
    {
        public static readonly NetIdComparer Instance = new NetIdComparer();
        public bool Equals(NetId x, NetId y) { return x.Equals(y); }
        public int GetHashCode(NetId obj) { return obj.GetHashCode(); }
    }

    /// <summary>Ordinal comparer for instance ids.</summary>
    public sealed class InstanceIdComparer : IEqualityComparer<ComponentInstanceId>
    {
        public static readonly InstanceIdComparer Instance = new InstanceIdComparer();
        public bool Equals(ComponentInstanceId x, ComponentInstanceId y) { return x.Equals(y); }
        public int GetHashCode(ComponentInstanceId obj) { return obj.GetHashCode(); }
    }
}
