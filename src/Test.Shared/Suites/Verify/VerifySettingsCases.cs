namespace Test.Shared.Suites.Verify
{
    using System;
    using System.IO;
    using System.Text.Json;
    using Mux.Core.Models;
    using Mux.Core.Settings;

    /// <summary>
    /// Verify cases for <see cref="VerifySettings"/>: defaults, clamping, JSON names, copies, and persistence.
    /// </summary>
    public static class VerifySettingsCases
    {
        #region Public-Methods

        /// <summary>
        /// Registers the cases.
        /// </summary>
        /// <param name="add">Adds a synchronous case.</param>
        public static void Register(Action<string, string, Action> add)
        {
            add("SettingsDefaults", "Verify is off by default with documented defaults", () =>
            {
                VerifySettings settings = new VerifySettings();
                MuxAssert.IsNull(settings.Command, "no command");
                MuxAssert.IsFalse(settings.Enabled, "off");
                MuxAssert.AreEqual(2, settings.MaxAttempts, "max attempts");
                MuxAssert.AreEqual(600000, settings.TimeoutMs, "timeout");
                MuxAssert.AreEqual(16384, settings.OutputBytes, "output");
                MuxAssert.IsNotNull(new MuxSettings().Verify, "MuxSettings has a verify group");
                MuxAssert.IsFalse(new MuxSettings().Verify.Enabled, "MuxSettings verify off");
            });
            add("SettingsClampEveryRange", "Every numeric verify setting clamps to its documented range", () =>
            {
                VerifySettings settings = new VerifySettings();
                settings.MaxAttempts = -5; MuxAssert.AreEqual(0, settings.MaxAttempts, "attempts low");
                settings.MaxAttempts = 99; MuxAssert.AreEqual(10, settings.MaxAttempts, "attempts high");
                settings.MaxAttempts = 7; MuxAssert.AreEqual(7, settings.MaxAttempts, "attempts in range");
                settings.TimeoutMs = 1; MuxAssert.AreEqual(VerifySettings.MinTimeoutMs, settings.TimeoutMs, "timeout low");
                settings.TimeoutMs = int.MaxValue; MuxAssert.AreEqual(VerifySettings.MaxTimeoutMs, settings.TimeoutMs, "timeout high");
                settings.TimeoutMs = -1; MuxAssert.AreEqual(VerifySettings.MinTimeoutMs, settings.TimeoutMs, "timeout negative");
                settings.OutputBytes = 0; MuxAssert.AreEqual(VerifySettings.MinOutputBytes, settings.OutputBytes, "output low");
                settings.OutputBytes = int.MaxValue; MuxAssert.AreEqual(VerifySettings.MaxOutputBytes, settings.OutputBytes, "output high");
                settings.OutputBytes = 5000; MuxAssert.AreEqual(5000, settings.OutputBytes, "output in range");
            });
            add("SettingsCommandTrimsAndBlankTurnsOff", "The command is trimmed, and blank or null turns verify off", () =>
            {
                VerifySettings settings = new VerifySettings { Command = "  dotnet test  " };
                MuxAssert.AreEqual("dotnet test", settings.Command, "trimmed");
                MuxAssert.IsTrue(settings.Enabled, "on");
                foreach (string? blank in new[] { null, string.Empty, "   ", "\t\n" })
                {
                    settings.Command = blank;
                    MuxAssert.IsNull(settings.Command, "blank becomes null");
                    MuxAssert.IsFalse(settings.Enabled, "blank turns off");
                }
            });
            add("SettingsJsonNames", "Verify settings use camelCase JSON names and do not write Enabled", () =>
            {
                VerifySettings settings = new VerifySettings { Command = "make test", MaxAttempts = 3, TimeoutMs = 5000, OutputBytes = 2048 };
                string json = JsonSerializer.Serialize(settings);
                MuxAssert.Contains("\"command\":\"make test\"", json, "command");
                MuxAssert.Contains("\"maxAttempts\":3", json, "maxAttempts");
                MuxAssert.Contains("\"timeoutMs\":5000", json, "timeoutMs");
                MuxAssert.Contains("\"outputBytes\":2048", json, "outputBytes");
                MuxAssert.DoesNotContain("nabled", json, "Enabled is not written");
                VerifySettings back = JsonSerializer.Deserialize<VerifySettings>("{\"command\":\" npm test \",\"maxAttempts\":50,\"timeoutMs\":10,\"outputBytes\":99999999}")!;
                MuxAssert.AreEqual("npm test", back.Command, "command trimmed on read");
                MuxAssert.AreEqual(10, back.MaxAttempts, "attempts clamped on read");
                MuxAssert.AreEqual(VerifySettings.MinTimeoutMs, back.TimeoutMs, "timeout clamped on read");
                MuxAssert.AreEqual(VerifySettings.MaxOutputBytes, back.OutputBytes, "output clamped on read");
                MuxSettings withNull = JsonSerializer.Deserialize<MuxSettings>("{\"verify\":null}")!;
                MuxAssert.IsNotNull(withNull.Verify, "null verify group becomes defaults");
            });
            add("SettingsCloneIsIndependent", "Clone copies every value and later edits do not leak", () =>
            {
                VerifySettings original = new VerifySettings { Command = "a", MaxAttempts = 4, TimeoutMs = 2000, OutputBytes = 3000 };
                VerifySettings copy = original.Clone();
                MuxAssert.AreEqual("a", copy.Command, "command");
                MuxAssert.AreEqual(4, copy.MaxAttempts, "attempts");
                MuxAssert.AreEqual(2000, copy.TimeoutMs, "timeout");
                MuxAssert.AreEqual(3000, copy.OutputBytes, "output");
                original.Command = "b";
                original.MaxAttempts = 1;
                MuxAssert.AreEqual("a", copy.Command, "copy keeps command");
                MuxAssert.AreEqual(4, copy.MaxAttempts, "copy keeps attempts");
            });
            add("SettingsSurviveSaveAndLoad", "Verify settings round-trip through settings.json and normalization", () =>
            {
                string dir = Path.Combine(Path.GetTempPath(), "mux-verify-cfg-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);
                try
                {
                    using (ConfigDirectory.PushOverride(dir))
                    {
                        MuxSettings settings = new MuxSettings();
                        settings.Verify = new VerifySettings { Command = "dotnet test src/Mux.sln", MaxAttempts = 5, TimeoutMs = 120000, OutputBytes = 4096 };
                        SettingsLoader.SaveSettings(settings);
                        string raw = File.ReadAllText(Path.Combine(dir, "settings.json"));
                        MuxAssert.Contains("\"verify\"", raw, "verify group written");
                        MuxSettings loaded = SettingsLoader.LoadSettings();
                        MuxAssert.AreEqual("dotnet test src/Mux.sln", loaded.Verify.Command, "command");
                        MuxAssert.AreEqual(5, loaded.Verify.MaxAttempts, "attempts");
                        MuxAssert.AreEqual(120000, loaded.Verify.TimeoutMs, "timeout");
                        MuxAssert.AreEqual(4096, loaded.Verify.OutputBytes, "output");
                    }
                }
                finally
                {
                    try { Directory.Delete(dir, true); } catch (IOException) { }
                }
            });
            add("NormalizerKeepsVerify", "SettingsNormalizer carries the verify group and copies it", () =>
            {
                MuxSettings settings = new MuxSettings();
                settings.Verify.Command = "go test ./...";
                settings.Verify.MaxAttempts = 3;
                MuxSettings normalized = SettingsNormalizer.Normalize(settings);
                MuxAssert.AreEqual("go test ./...", normalized.Verify.Command, "command kept");
                MuxAssert.AreEqual(3, normalized.Verify.MaxAttempts, "attempts kept");
                MuxAssert.IsFalse(ReferenceEquals(settings.Verify, normalized.Verify), "copied, not shared");
            });
        }

        #endregion
    }
}
