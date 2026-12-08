namespace ChronoBlackbox.QuantumCore
{
    public struct QuantumCoreTelemetry
    {
        public float Stability01;
        public bool HashIntegrityValid;
        public int CurrentTick;
        public int InterceptCount;
    }

    public interface IQuantumCoreTelemetrySink
    {
        void ApplyTelemetry(in QuantumCoreTelemetry telemetry);
    }
}
