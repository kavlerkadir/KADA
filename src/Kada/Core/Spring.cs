namespace Kada.Core;

/// <summary>Sönümlü yay. Hedef yolda değişebilir; hız korunduğu için hareket kesilmez.</summary>
public sealed class Spring(double value, double stiffness = 420, double damping = 34)
{
    public double Value { get; private set; } = value;
    public double Target { get; set; } = value;
    public double Velocity { get; private set; }

    public bool Settled => Value == Target && Velocity == 0;

    public void Snap(double v) { Value = Target = v; Velocity = 0; }

    public void Step(double dt)
    {
        if (Settled) return;
        // Takılan bir kare sonrası sıçramayı önle, küçük adımlarla kararlı kal.
        dt = Math.Clamp(dt, 0, 0.064);
        while (dt > 0)
        {
            var h = Math.Min(dt, 0.004);
            Velocity += (stiffness * (Target - Value) - damping * Velocity) * h;
            Value += Velocity * h;
            dt -= h;
        }
        if (Math.Abs(Target - Value) < 0.002 * Math.Max(1, Math.Abs(Target)) && Math.Abs(Velocity) < 0.5)
            Snap(Target);
    }
}
