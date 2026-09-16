// =====================================================================
// ENF OcsFFT — Core / Profile.cs
// ---------------------------------------------------------------------------
// Profiles: a named set of command buttons plus its own send history, and
// the manager that owns the profile collection. Ported from
// serial_console/models/profile.py + core/profiles.py.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core
{
    /// <summary>
    /// A device-specific working set. A profile owns its command buttons and
    /// its send history so that switching from, say, "ESP32" to
    /// "Motor Controller" swaps the whole context at once instead of mixing
    /// unrelated commands together.
    /// </summary>
    public sealed class Profile
    {
        public const int MaxNameLength = 64;
        public const int DefaultButtonCount = 20;

        public string Id = CommandButton.NewId();
        public string Name = "Default";
        public string Description = "";
        public List<CommandButton> Buttons = new List<CommandButton>();
        public List<string> History = new List<string>();

        public void Validate()
        {
            if (string.IsNullOrEmpty((Name ?? "").Trim()))
            {
                throw new ValidationError("Profile name cannot be empty.");
            }
            if (Name.Trim().Length > MaxNameLength)
            {
                throw new ValidationError("Profile name is too long (maximum " + MaxNameLength + " characters).");
            }
            foreach (CommandButton button in Buttons)
            {
                button.Validate();
            }
        }

        public Profile Duplicate(string newName = null)
        {
            string name = newName ?? (Name + " copy");
            if (name.Length > MaxNameLength) name = name.Substring(0, MaxNameLength);
            var clone = new Profile
            {
                Id = CommandButton.NewId(),
                Name = name,
                Description = Description,
                History = new List<string>(History)
            };
            foreach (CommandButton b in Buttons)
            {
                clone.Buttons.Add(b.Duplicate(string.Empty));
            }
            return clone;
        }

        public CommandButton Find(string buttonId)
        {
            foreach (CommandButton button in Buttons)
            {
                if (button.Id == buttonId) return button;
            }
            return null;
        }

        public int IndexOf(string buttonId)
        {
            for (int i = 0; i < Buttons.Count; i++)
            {
                if (Buttons[i].Id == buttonId) return i;
            }
            return -1;
        }

        /// <summary>A fresh profile pre-populated with blank starter buttons.</summary>
        public static Profile CreateStarter(string name = "Default", int buttonCount = DefaultButtonCount)
        {
            var profile = new Profile { Name = string.IsNullOrEmpty(name) ? "Default" : name };
            for (int i = 1; i <= buttonCount; i++)
            {
                profile.Buttons.Add(new CommandButton { Name = "Command " + i });
            }
            return profile;
        }

        // ------------------------------------------------------------------
        // Serialisation
        // ------------------------------------------------------------------
        public Dictionary<string, object> ToDict()
        {
            var buttons = new List<object>();
            foreach (CommandButton b in Buttons) buttons.Add(b.ToDict());
            return new Dictionary<string, object>
            {
                { "id", Id },
                { "name", Name },
                { "description", Description ?? "" },
                { "buttons", buttons },
                { "history", new List<string>(History) }
            };
        }

        public static Profile FromDict(object raw)
        {
            var dict = raw as IDictionary<string, object>;
            if (dict == null)
            {
                throw new ValidationError("Profile entry is not an object.");
            }

            var buttons = new List<CommandButton>();
            object rawButtons = Dicts.Get(dict, "buttons");
            var buttonList = rawButtons as System.Collections.IEnumerable;
            if (buttonList != null && !(rawButtons is string))
            {
                foreach (object entry in buttonList)
                {
                    try
                    {
                        buttons.Add(CommandButton.FromDict(entry));
                    }
                    catch (ValidationError)
                    {
                        continue; // skip corrupt buttons, keep the rest
                    }
                }
            }

            var history = new List<string>();
            object rawHistory = Dicts.Get(dict, "history");
            var historyList = rawHistory as System.Collections.IEnumerable;
            if (historyList != null && !(rawHistory is string))
            {
                foreach (object item in historyList)
                {
                    if (item is string || item is int || item is long || item is double)
                    {
                        history.Add(Convert.ToString(item, System.Globalization.CultureInfo.InvariantCulture));
                    }
                }
            }

            string name = (Dicts.AsString(dict, "name", "Profile") ?? "Profile").Trim();
            if (name.Length == 0) name = "Profile";
            if (name.Length > MaxNameLength) name = name.Substring(0, MaxNameLength);

            string id = Dicts.AsString(dict, "id", "");
            if (id.Length == 0) id = CommandButton.NewId();

            return new Profile
            {
                Id = id,
                Name = name,
                Description = Dicts.AsString(dict, "description", ""),
                Buttons = buttons,
                History = history
            };
        }
    }

    /// <summary>
    /// Owns the profile collection, the active profile id and the send
    /// history of the active profile. Persisted as part of AppConfig.
    /// </summary>
    public sealed class ProfileManager
    {
        private readonly List<Profile> _profiles = new List<Profile>();

        public IReadOnlyList<Profile> Profiles
        {
            get { return _profiles; }
        }

        public string ActiveProfileId { get; set; }

        /// <summary>Fired whenever the collection or the active profile changes.</summary>
        public event Action Changed;

        public Profile ActiveProfile
        {
            get
            {
                Profile active = Find(ActiveProfileId);
                if (active == null && _profiles.Count > 0)
                {
                    active = _profiles[0];
                    ActiveProfileId = active.Id;
                }
                return active;
            }
        }

        public Profile Find(string profileId)
        {
            foreach (Profile p in _profiles)
            {
                if (p.Id == profileId) return p;
            }
            return null;
        }

        public int IndexOf(string profileId)
        {
            for (int i = 0; i < _profiles.Count; i++)
            {
                if (_profiles[i].Id == profileId) return i;
            }
            return -1;
        }

        /// <summary>Replace the whole collection (used by config loading and import).</summary>
        public void SetProfiles(IEnumerable<Profile> profiles, string activeProfileId)
        {
            _profiles.Clear();
            if (profiles != null)
            {
                _profiles.AddRange(profiles);
            }
            if (_profiles.Count == 0)
            {
                Profile starter = Profile.CreateStarter();
                _profiles.Add(starter);
                ActiveProfileId = starter.Id;
            }
            else
            {
                ActiveProfileId = Find(activeProfileId) != null ? activeProfileId : _profiles[0].Id;
            }
            OnChanged();
        }

        public Profile Add(string name)
        {
            string finalName = MakeUniqueName(string.IsNullOrEmpty(name) ? "New Profile" : name);
            var profile = new Profile { Name = finalName };
            _profiles.Add(profile);
            OnChanged();
            return profile;
        }

        public Profile Add(Profile profile)
        {
            if (profile == null) return null;
            if (Find(profile.Id) != null) profile.Id = CommandButton.NewId();
            profile.Name = MakeUniqueName(profile.Name);
            _profiles.Add(profile);
            OnChanged();
            return profile;
        }

        public bool Remove(string profileId)
        {
            if (_profiles.Count <= 1) return false; // never leave the manager empty
            int index = IndexOf(profileId);
            if (index < 0) return false;
            _profiles.RemoveAt(index);
            if (ActiveProfileId == profileId)
            {
                ActiveProfileId = _profiles[Math.Min(index, _profiles.Count - 1)].Id;
            }
            OnChanged();
            return true;
        }

        public void SetActive(string profileId)
        {
            if (Find(profileId) == null) return;
            ActiveProfileId = profileId;
            OnChanged();
        }

        public void RaiseChanged()
        {
            OnChanged();
        }

        private string MakeUniqueName(string baseName)
        {
            string name = baseName;
            int suffix = 2;
            while (NameExists(name))
            {
                name = baseName + " " + suffix;
                suffix++;
                if (name.Length > Profile.MaxNameLength)
                {
                    name = baseName.Substring(0, Profile.MaxNameLength - 3) + " " + suffix;
                }
            }
            return name;
        }

        private bool NameExists(string name)
        {
            foreach (Profile p in _profiles)
            {
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private void OnChanged()
        {
            Action handler = Changed;
            if (handler != null) handler();
        }
    }
}
