using System;
using System.IO;
using UnityEngine;
using ChronoBlackbox.Core;
using ChronoBlackbox.Forensics;

namespace ChronoBlackbox.QuantumCore
{
    public sealed class PrimitiveArenaBootstrap : MonoBehaviour, IQuantumCoreTelemetrySink
    {
        private const int MaxTrailPoints = 32;

        [Header("Scenario Source")]
        [SerializeField] private TextAsset scenarioJsonOverride;
        [SerializeField] private string streamingScenarioFile = "breach_01.json";
        [SerializeField] private bool autoPlay = true;

        [Header("Optional Telemetry Sink")]
        [SerializeField] private MonoBehaviour telemetrySinkComponent;

        private FixedPointTimelineEngine _engine;
        private ForensicLogValidator _validator;
        private ForensicVerificationResult _forensicResult;
        private IQuantumCoreTelemetrySink _externalSink;

        private Transform _coreTransform;
        private Renderer _coreRenderer;
        private Transform[] _actorTransforms = Array.Empty<Transform>();
        private Transform[] _decoyTransforms = Array.Empty<Transform>();
        private LineRenderer[] _trailRenderers = Array.Empty<LineRenderer>();
        private int[] _trailCounts = Array.Empty<int>();

        private Material _floorMat;
        private Material _railMat;
        private Material _coreValidMat;
        private Material _coreCorruptMat;
        private Material _invMat;
        private Material _ghostMat;
        private Material _sentinelMat;
        private Material _hazardMat;
        private Material _decoyMat;
        private Material _trailMat;

        private float _tickAccumulator;
        private bool _initialized;

        public FixedPointTimelineEngine Engine => _engine;
        public ForensicVerificationResult ForensicResult => _forensicResult;

        private void Awake()
        {
            _engine = new FixedPointTimelineEngine();
            _validator = new ForensicLogValidator();
            _externalSink = telemetrySinkComponent as IQuantumCoreTelemetrySink;

            CreateSharedMaterials();
            string json = LoadScenarioJson();
            if (string.IsNullOrEmpty(json))
            {
                Debug.LogError("[ChronoBlackbox] Failed to locate breach scenario JSON.");
                enabled = false;
                return;
            }

            BreachScenarioData scenario = JsonUtility.FromJson<BreachScenarioData>(json);
            if (scenario == null)
            {
                Debug.LogError("[ChronoBlackbox] Failed to parse breach scenario JSON.");
                enabled = false;
                return;
            }
            _forensicResult = _validator.VerifyChain(scenario.genesisHash, scenario.forensicLog);
            _engine.LoadScenario(scenario, _forensicResult.IsValid);

            BuildPrimitiveArena(scenario);
            ApplyTelemetry(new QuantumCoreTelemetry
            {
                Stability01 = _engine.Integrity01,
                HashIntegrityValid = _forensicResult.IsValid,
                CurrentTick = 0,
                InterceptCount = 0
            });

            _initialized = true;
        }

        private void FixedUpdate()
        {
            if (!_initialized || !autoPlay || _engine.IsComplete) return;

            _tickAccumulator += Time.fixedDeltaTime;
            while (_tickAccumulator >= SimulationConstants.FixedDeltaSeconds && !_engine.IsComplete)
            {
                _tickAccumulator -= SimulationConstants.FixedDeltaSeconds;
                if (_engine.StepTick())
                {
                    SyncPrimitivesAndTrails();
                    var telemetry = new QuantumCoreTelemetry
                    {
                        Stability01 = _engine.Integrity01,
                        HashIntegrityValid = _engine.HashChainValid,
                        CurrentTick = _engine.CurrentTick,
                        InterceptCount = _engine.InterceptCount
                    };
                    ApplyTelemetry(in telemetry);
                    _externalSink?.ApplyTelemetry(in telemetry);
                }
            }
        }

        public void ApplyTelemetry(in QuantumCoreTelemetry telemetry)
        {
            if (_coreRenderer != null)
            {
                _coreRenderer.sharedMaterial = telemetry.HashIntegrityValid ? _coreValidMat : _coreCorruptMat;
            }

            if (_coreTransform != null)
            {
                float scale = 0.7f + 0.5f * Mathf.Clamp01(telemetry.Stability01);
                _coreTransform.localScale = new Vector3(scale, scale, scale);
            }
        }

        private void SyncPrimitivesAndTrails()
        {
            int count = _engine.ActorCount;
            for (int i = 0; i < count; i++)
            {
                ref readonly ActorSimState actor = ref _engine.GetActor(i);
                float wx = actor.XMilli * 0.001f;
                float wz = actor.ZMilli * 0.001f;
                var pos = new Vector3(wx, 0.5f, wz);

                _actorTransforms[i].position = pos;

                bool showDecoy = (actor.Flags & ActorStateFlags.DecoyActive) != 0;
                if (_decoyTransforms[i].gameObject.activeSelf != showDecoy)
                {
                    _decoyTransforms[i].gameObject.SetActive(showDecoy);
                }
                if (showDecoy)
                {
                    _decoyTransforms[i].position = new Vector3(actor.DecoyXMilli * 0.001f, 0.25f, actor.DecoyZMilli * 0.001f);
                }

                LineRenderer lr = _trailRenderers[i];
                int n = _trailCounts[i];
                if (n < MaxTrailPoints)
                {
                    lr.positionCount = n + 1;
                    lr.SetPosition(n, pos);
                    _trailCounts[i] = n + 1;
                }
                else
                {
                    for (int p = 0; p < MaxTrailPoints - 1; p++)
                    {
                        lr.SetPosition(p, lr.GetPosition(p + 1));
                    }
                    lr.SetPosition(MaxTrailPoints - 1, pos);
                }
            }
        }

        private void BuildPrimitiveArena(BreachScenarioData scenario)
        {
            // Floor Quad (2 tris)
            float width = Mathf.Max(2f, scenario.vaultBounds.maxX - scenario.vaultBounds.minX);
            float depth = Mathf.Max(2f, scenario.vaultBounds.maxZ - scenario.vaultBounds.minZ);
            float cx = (scenario.vaultBounds.minX + scenario.vaultBounds.maxX) * 0.5f;
            float cz = (scenario.vaultBounds.minZ + scenario.vaultBounds.maxZ) * 0.5f;

            GameObject floor = CreatePrimitive("VaultFloor", PrimitiveType.Quad, new Vector3(cx, 0f, cz), new Vector3(width, depth, 1f), _floorMat);
            floor.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            // 4 Cube perimeter rails (48 tris)
            CreatePrimitive("Rail_N", PrimitiveType.Cube, new Vector3(cx, 0.15f, scenario.vaultBounds.maxZ), new Vector3(width, 0.3f, 0.15f), _railMat);
            CreatePrimitive("Rail_S", PrimitiveType.Cube, new Vector3(cx, 0.15f, scenario.vaultBounds.minZ), new Vector3(width, 0.3f, 0.15f), _railMat);
            CreatePrimitive("Rail_E", PrimitiveType.Cube, new Vector3(scenario.vaultBounds.maxX, 0.15f, cz), new Vector3(0.15f, 0.3f, depth), _railMat);
            CreatePrimitive("Rail_W", PrimitiveType.Cube, new Vector3(scenario.vaultBounds.minX, 0.15f, cz), new Vector3(0.15f, 0.3f, depth), _railMat);

            // Quantum Core Sphere (~768 tris)
            var coreGo = CreatePrimitive(
                "QuantumCore",
                PrimitiveType.Sphere,
                new Vector3(scenario.corePosition.x, 0.6f, scenario.corePosition.z),
                Vector3.one * 1.1f,
                _forensicResult.IsValid ? _coreValidMat : _coreCorruptMat);
            _coreTransform = coreGo.transform;
            _coreRenderer = coreGo.GetComponent<Renderer>();

            // Hazard markers (Cube pads, 12 tris each)
            for (int i = 0; i < _engine.HazardCount; i++)
            {
                ref readonly HazardSimState hz = ref _engine.GetHazard(i);
                float d = (hz.RadiusMilli * 0.001f) * 2f;
                CreatePrimitive($"Hazard_{i}", PrimitiveType.Cube, new Vector3(hz.XMilli * 0.001f, 0.04f, hz.ZMilli * 0.001f), new Vector3(d, 0.08f, d), _hazardMat);
            }

            // Actors (1 Capsule for Investigator ~768 tris; Cubes for Ghost/Sentinel 12 tris each -> < 1.8k total)
            int actorCount = _engine.ActorCount;
            _actorTransforms = new Transform[actorCount];
            _decoyTransforms = new Transform[actorCount];
            _trailRenderers = new LineRenderer[actorCount];
            _trailCounts = new int[actorCount];

            for (int i = 0; i < actorCount; i++)
            {
                ref readonly ActorSimState a = ref _engine.GetActor(i);
                PrimitiveType shape = a.Role == ActorRole.Investigator ? PrimitiveType.Capsule : PrimitiveType.Cube;
                Material mat = a.Role == ActorRole.Investigator ? _invMat : (a.Role == ActorRole.Ghost ? _ghostMat : _sentinelMat);
                Vector3 pos = new Vector3(a.XMilli * 0.001f, 0.5f, a.ZMilli * 0.001f);

                GameObject actorGo = CreatePrimitive(a.ActorId, shape, pos, new Vector3(0.75f, 0.9f, 0.75f), mat);
                _actorTransforms[i] = actorGo.transform;

                GameObject decoyGo = CreatePrimitive($"{a.ActorId}_Decoy", PrimitiveType.Cube, pos, new Vector3(0.45f, 0.45f, 0.45f), _decoyMat);
                decoyGo.SetActive(false);
                _decoyTransforms[i] = decoyGo.transform;

                var trailGo = new GameObject($"{a.ActorId}_Trail");
                trailGo.transform.SetParent(transform, false);
                var lr = trailGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.startWidth = 0.08f;
                lr.endWidth = 0.02f;
                lr.sharedMaterial = _trailMat;
                lr.positionCount = 1;
                lr.SetPosition(0, pos);
                _trailRenderers[i] = lr;
                _trailCounts[i] = 1;
            }
        }

        private GameObject CreatePrimitive(string objName, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = objName;
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            Collider col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            Renderer r = go.GetComponent<Renderer>();
            if (r != null) r.sharedMaterial = mat;
            return go;
        }

        private void CreateSharedMaterials()
        {
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            if (unlit == null) unlit = Shader.Find("Unlit/Color");
            if (unlit == null) unlit = Shader.Find("Sprites/Default");

            _floorMat = MakeMat(unlit, new Color(0.08f, 0.10f, 0.14f, 1f));
            _railMat = MakeMat(unlit, new Color(0.22f, 0.30f, 0.40f, 1f));
            _coreValidMat = MakeMat(unlit, new Color(0.10f, 0.85f, 0.95f, 1f));
            _coreCorruptMat = MakeMat(unlit, new Color(0.95f, 0.18f, 0.25f, 1f));
            _invMat = MakeMat(unlit, new Color(0.20f, 0.95f, 0.55f, 1f));
            _ghostMat = MakeMat(unlit, new Color(0.95f, 0.55f, 0.15f, 1f));
            _sentinelMat = MakeMat(unlit, new Color(0.75f, 0.45f, 0.95f, 1f));
            _hazardMat = MakeMat(unlit, new Color(0.75f, 0.15f, 0.15f, 1f));
            _decoyMat = MakeMat(unlit, new Color(0.95f, 0.90f, 0.25f, 1f));

            Shader trailShader = Shader.Find("Sprites/Default");
            if (trailShader == null) trailShader = unlit;
            _trailMat = MakeMat(trailShader, new Color(0.55f, 0.85f, 1.0f, 0.85f));
        }

        private static Material MakeMat(Shader shader, Color color)
        {
            var mat = new Material(shader);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            return mat;
        }

        private string LoadScenarioJson()
        {
            if (scenarioJsonOverride != null) return scenarioJsonOverride.text;

            string streamingPath = Path.Combine(Application.streamingAssetsPath, streamingScenarioFile);
            if (File.Exists(streamingPath)) return File.ReadAllText(streamingPath);

            string sharedFallback = Path.GetFullPath(Path.Combine(Application.dataPath, "../../SharedSchema", streamingScenarioFile));
            if (File.Exists(sharedFallback)) return File.ReadAllText(sharedFallback);

            return string.Empty;
        }

        private void OnDestroy()
        {
            _engine?.Dispose();
            _validator?.Dispose();
            DestroyMat(_floorMat);
            DestroyMat(_railMat);
            DestroyMat(_coreValidMat);
            DestroyMat(_coreCorruptMat);
            DestroyMat(_invMat);
            DestroyMat(_ghostMat);
            DestroyMat(_sentinelMat);
            DestroyMat(_hazardMat);
            DestroyMat(_decoyMat);
            DestroyMat(_trailMat);
        }

        private static void DestroyMat(Material mat)
        {
            if (mat != null) Destroy(mat);
        }
    }
}
