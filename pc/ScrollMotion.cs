using System;

// Position stays fractional between frames, even though WinForms scrolls in whole pixels.
sealed class ScrollMotion
{
    double position, velocity, target;
    public int Offset => (int)Math.Round(position);
    public bool Moving => Offset != (int)Math.Round(target);

    public void Reset(int offset)
    {
        position = target = offset;
        velocity = 0;
    }

    public void Add(double delta, int limit)
    {
        // More input in the same direction extends the current movement. A reversal
        // cancels any distance still queued in the old direction.
        if ((target-position)*delta < 0) Reset(Offset);
        target = Math.Clamp(target + delta, 0, limit);
    }

    public int Finish()
    {
        position = target;
        velocity = 0;
        return Offset;
    }

    public int Advance(double seconds, int limit)
    {
        target = Math.Min(target, limit);
        // Exact critically damped response. A delayed frame advances by elapsed time
        // without overshooting, and wheel events don't restart an easing curve.
        const double rate = 42;
        double offset = position - target;
        double response = velocity + rate*offset;
        double decay = Math.Exp(-rate*seconds);
        position = target + (offset + response*seconds)*decay;
        velocity = (velocity - rate*response*seconds)*decay;
        return !Moving || position > limit || position < 0 ? Finish() : Offset;
    }
}
