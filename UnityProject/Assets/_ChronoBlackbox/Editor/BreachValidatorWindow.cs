using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;
using ChronoBlackbox.Core;
using ChronoBlackbox.Forensics;

namespace ChronoBlackbox.Editor
{
    public sealed class BreachValidatorWindow : EditorWindow
    {
        [Serializable]
        private sealed class UnityBenchmarkReport
        {
            public string engine = "UnityEngineB";
            public string scenarioId;
            public int totalTicks;
            public int integrityMilli;
            public int interceptCount;
            public string coreOutcome;
            public bool hashChainValid;
            public int firstTamperedSeq;
            public string chainRootHash;
            public string finalStateHash;
            public double verifyMs;
            public double simMs;
        }

        private string _scenarioPath;
        private string _statusSummary = "Ready. Click 'Validate & Benchmark' to run.";
        private string _chainRootHash = "-";
        private string _finalStateHash = "-";
        private int _firstTamperedSeq = -1;
        private bool _lastValid;
        private readonly List<string> _warnings = new List<string>();
        private RelicSeedData _lastSeed;
        private UnityBenchmarkReport _lastReport;

        [MenuItem("Chrono-Blackbox/Breach Validator")]
        public static void ShowWindow()
        {
            GetWindow<BreachValidatorWindow>("Breach Validator");
        }

        private void OnEnable()
        {
            if (string.IsNullOrEmpty(_scenarioPath))
            {
                _scenarioPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../SharedSchema/breach_01.json"));
            }
        }

        private void OnGUI()
        {
            EditorGUILayout.LabelField("CHRONO-BLACKBOX // BREACH VALIDATOR", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            _scenarioPath = EditorGUILayout.TextField("Scenario JSON", _scenarioPath);
            if (GUILayout.Button("Browse", GUILayout.Width(70f)))
            {
                string picked = EditorUtility.OpenFilePanel("Select Breach Scenario JSON", Path.GetDirectoryName(_scenarioPath), "json");
                if (!string.IsNullOrEmpty(picked)) _scenarioPath = picked;
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Validate & Benchmark")) RunValidation();
            GUI.enabled = _lastSeed != null;
            if (GUILayout.Button("Export Seed & Benchmark")) ExportOutputs();
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.HelpBox(_statusSummary, _lastValid ? MessageType.Info : MessageType.Warning);
            EditorGUILayout.LabelField("First Tampered Seq", _firstTamperedSeq.ToString());
            EditorGUILayout.SelectableLabel($"Chain Root: {_chainRootHash}", EditorStyles.textField, GUILayout.Height(18f));
            EditorGUILayout.SelectableLabel($"Final State Hash: {_finalStateHash}", EditorStyles.textField, GUILayout.Height(18f));

            if (_warnings.Count > 0)
            {
                EditorGUILayout.Space(4f);
                EditorGUILayout.LabelField("Contract Checks", EditorStyles.boldLabel);
                for (int i = 0; i < _warnings.Count; i++)
                {
                    EditorGUILayout.LabelField("- " + _warnings[i], EditorStyles.wordWrappedMiniLabel);
                }
            }
        }

        private const long MaxScenarioBytes = 2 * 1024 * 1024;

        private void RunValidation()
        {
            _warnings.Clear();
            _lastSeed = null;
            _lastReport = null;

            if (string.IsNullOrEmpty(_scenarioPath) || !File.Exists(_scenarioPath))
            {
                _lastValid = false;
                _statusSummary = $"File not found: {_scenarioPath}";
                return;
            }

            var info = new FileInfo(_scenarioPath);
            if (info.Length > MaxScenarioBytes)
            {
                _lastValid = false;
                _statusSummary = $"Scenario exceeds 2 MB limit ({info.Length} bytes).";
                return;
            }

            BreachScenarioData scenario;
            try
            {
                scenario = JsonUtility.FromJson<BreachScenarioData>(File.ReadAllText(_scenarioPath));
            }
            catch (Exception ex)
            {
                _lastValid = false;
                _statusSummary = $"Malformed JSON: {ex.Message}";
                return;
            }

            if (scenario == null)
            {
                _lastValid = false;
                _statusSummary = "Failed to deserialize BreachScenarioData.";
                return;
            }

            ValidateContractBounds(scenario);

            var sw = Stopwatch.StartNew();
            ForensicVerificationResult forensic;
            using (var validator = new ForensicLogValidator())
            {
                forensic = validator.VerifyChain(scenario.genesisHash, scenario.forensicLog);
            }
            sw.Stop();
            double verifyMs = sw.Elapsed.TotalMilliseconds;

            sw.Restart();
            string finalHash;
            CoreOutcome outcome;
            int integrityMilli;
            int intercepts;
            int ticks;
            using (var engine = new FixedPointTimelineEngine())
            {
                engine.LoadScenario(scenario, forensic.IsValid);
                engine.RunToEnd();
                ticks = engine.CurrentTick;
                integrityMilli = engine.IntegrityMilli;
                intercepts = engine.InterceptCount;
                outcome = engine.ComputeOutcome();
                finalHash = engine.ComputeFinalStateHash();
                _lastSeed = engine.ExportRelicSeed(
                    forensic.ChainRootHash,
                    forensic.VerifiedEntries,
                    forensic.FirstTamperedSeq,
                    DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"));
            }
            sw.Stop();
            double simMs = sw.Elapsed.TotalMilliseconds;

            _firstTamperedSeq = forensic.FirstTamperedSeq;
            _chainRootHash = forensic.ChainRootHash;
            _finalStateHash = finalHash;
            _lastValid = forensic.IsValid && _warnings.Count == 0;

            _lastReport = new UnityBenchmarkReport
            {
                scenarioId = scenario.scenarioId,
                totalTicks = ticks,
                integrityMilli = integrityMilli,
                interceptCount = intercepts,
                coreOutcome = outcome.ToString(),
                hashChainValid = forensic.IsValid,
                firstTamperedSeq = forensic.FirstTamperedSeq,
                chainRootHash = forensic.ChainRootHash,
                finalStateHash = finalHash,
                verifyMs = verifyMs,
                simMs = simMs
            };

            _statusSummary = $"Outcome={outcome} | Ticks={ticks} | Integrity={integrityMilli}m | Intercepts={intercepts} | " +
                             $"Chain={(forensic.IsValid ? "VALID" : $"TAMPERED@{forensic.FirstTamperedSeq}")} | " +
                             $"Verify={verifyMs:F3}ms Sim={simMs:F3}ms";
        }

        private void ValidateContractBounds(BreachScenarioData s)
        {
            if (s.tickRateHz != SimulationConstants.TickRateHz) _warnings.Add($"tickRateHz={s.tickRateHz} != {SimulationConstants.TickRateHz}");
            if (s.totalTicks != SimulationConstants.TotalTicks) _warnings.Add($"totalTicks={s.totalTicks} != {SimulationConstants.TotalTicks}");
            if (!ForensicLogValidator.IsValidHex64(s.genesisHash)) _warnings.Add("Invalid 64-hex genesisHash.");
            if (!IsFinite(s.vaultBounds.minX) || !IsFinite(s.vaultBounds.maxX) || !IsFinite(s.vaultBounds.minZ) || !IsFinite(s.vaultBounds.maxZ) ||
                s.vaultBounds.minX >= s.vaultBounds.maxX || s.vaultBounds.minZ >= s.vaultBounds.maxZ)
            {
                _warnings.Add("Invalid vaultBounds.");
            }
            if (!IsFinite(s.coreRadius) || s.coreRadius <= 0f || !IsFinite(s.maxIntegrity) || s.maxIntegrity <= 0f)
            {
                _warnings.Add("coreRadius and maxIntegrity must be finite and > 0.");
            }
            if (s.agents == null || s.agents.Count == 0) _warnings.Add("Scenario has no agents.");

            if (s.hazards != null)
            {
                for (int i = 0; i < s.hazards.Count; i++)
                {
                    HazardZoneData h = s.hazards[i];
                    if (h.activeFromTick < 0 || h.activeToTick > s.totalTicks || h.activeFromTick > h.activeToTick)
                    {
                        _warnings.Add($"Hazard[{i}] tick window [{h.activeFromTick},{h.activeToTick}] invalid.");
                    }
                }
            }

            if (s.commandTimeline != null)
            {
                for (int i = 0; i < s.commandTimeline.Count; i++)
                {
                    int t = s.commandTimeline[i].tick;
                    if (t < 0 || t >= s.totalTicks) _warnings.Add($"Command[{i}] tick={t} out of [0,{s.totalTicks - 1}].");
                }
            }
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        private void ExportOutputs()
        {
            if (_lastSeed == null || _lastReport == null) return;
            string researchDir = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Research"));
            Directory.CreateDirectory(researchDir);

            string seedPath = Path.Combine(researchDir, "unity_relic_seed.json");
            string benchPath = Path.Combine(researchDir, "unity_benchmark.json");
            File.WriteAllText(seedPath, JsonUtility.ToJson(_lastSeed, true));
            File.WriteAllText(benchPath, JsonUtility.ToJson(_lastReport, true));
            AssetDatabase.Refresh();
            _statusSummary = $"Exported unity_relic_seed.json & unity_benchmark.json to {researchDir}";
        }
    }
}
