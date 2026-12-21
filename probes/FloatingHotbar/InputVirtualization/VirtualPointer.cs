namespace TeamBar.InputVirtualization;

internal enum PointerStopReason { None, Disabled, SourceLost, RecipientForeground, GeometryChanged, LeaseExpired, QueueOverflow, InvalidInput }

// Relative movement is in device units, independently of absolute UI coordinates.
// Buttons are a complete eight-button snapshot. Wheel is a signed device delta.
internal readonly record struct PointerPacket(long Epoch, long When, NormalizedPoint Position,
    int DeltaX, int DeltaY, byte Buttons, int Wheel);

internal readonly record struct PointerState(bool Active, bool HasPosition, InputSurface Surface,
    NormalizedPoint Position, int DeltaX, int DeltaY, byte Buttons, byte ReleasedButtons,
    int Wheel, long Sequence, PointerStopReason StopReason)
{
    internal long Epoch { get; init; }
    internal bool CursorVisible => Active && HasPosition;
    internal Point LogicalPoint => Surface.LogicalPoint(Position);
    internal Point DisplayPoint => Surface.DisplayPoint(Position);
}

// Per-recipient state, not a desktop cursor. No Win32 input calls or target memory access.
// The future native transport must carry epochs, revisions and explicit release acknowledgement.
internal sealed class VirtualPointer
{
    internal const int Capacity = 64;
    internal const long LeaseMs = 750, MaxQueuedAgeMs = 350;
    private readonly object gate = new();
    private readonly (PointerPacket Packet, bool Transition)[] queue = new (PointerPacket, bool)[Capacity];
    private int head, count;
    private InputSurface surface;
    private NormalizedPoint position;
    private long epoch, leaseUntil, lastWhen, lastClock, sequence;
    private bool active, hasPosition;
    private byte buttons, offeredButtons, releases;
    private PointerStopReason reason;

    internal int Queued { get { lock (gate) return count; } }

    internal bool Begin(InputSurface target, long nextEpoch, long now)
    {
        lock (gate)
        {
            if (!target.Valid || now < 0 || now > long.MaxValue - LeaseMs || nextEpoch <= epoch || active || releases != 0) return false;
            surface = target; epoch = nextEpoch; lastWhen = lastClock = now; leaseUntil = now + LeaseMs;
            head = count = 0; buttons = offeredButtons = 0; hasPosition = false; active = true; reason = PointerStopReason.None;
            return true;
        }
    }

    internal bool Renew(long token, long now)
    {
        lock (gate)
        {
            if (token != epoch) return false;
            if (!CheckClock(now)) return false;
            leaseUntil = Math.Max(leaseUntil, now + LeaseMs);
            return true;
        }
    }

    internal bool Publish(PointerPacket packet, InputSurface expectedSurface, long now)
    {
        lock (gate)
        {
            // A stale producer must not cancel a newer connection.
            if (!active || packet.Epoch != epoch || expectedSurface != surface) return false;
            if (!CheckClock(now)) return false;
            if (!packet.Position.Valid || packet.When < lastWhen || packet.When > now || lastClock - packet.When > MaxQueuedAgeMs ||
                Math.Abs((long)packet.DeltaX) > 1_000_000 || Math.Abs((long)packet.DeltaY) > 1_000_000 || Math.Abs((long)packet.Wheel) > 120_000)
            { StopCore(PointerStopReason.InvalidInput); return false; }
            bool transition = packet.Buttons != offeredButtons;
            // Only consecutive pure motion coalesces. Never overwrite the point of a press/release/wheel event.
            int tail = (head + count - 1 + Capacity) % Capacity;
            if (!transition && packet.Wheel == 0 && count > 0 && !queue[tail].Transition && queue[tail].Packet.Wheel == 0)
            {
                var old = queue[tail].Packet;
                long dx = (long)old.DeltaX + packet.DeltaX, dy = (long)old.DeltaY + packet.DeltaY;
                if (Math.Abs(dx) > 1_000_000 || Math.Abs(dy) > 1_000_000)
                { StopCore(PointerStopReason.QueueOverflow); return false; }
                // Retain oldest enqueue time so continuous movement cannot freshen an unread backlog forever.
                queue[tail] = (packet with { When = old.When, DeltaX = (int)dx, DeltaY = (int)dy }, false);
            }
            else
            {
                if (count == Capacity) { StopCore(PointerStopReason.QueueOverflow); return false; }
                queue[(head + count) % Capacity] = (packet, transition); count++;
            }
            offeredButtons = packet.Buttons; lastWhen = packet.When; leaseUntil = Math.Max(leaseUntil, now + LeaseMs);
            return true;
        }
    }

    internal PointerState Poll(long now, bool recipientForeground = false)
    {
        lock (gate)
        {
            if (recipientForeground) StopCore(PointerStopReason.RecipientForeground);
            CheckClock(now);
            int dx = 0, dy = 0, wheel = 0;
            if (active && count != 0)
            {
                var packet = queue[head].Packet; head = (head + 1) % Capacity; count--;
                releases |= (byte)(buttons & ~packet.Buttons);
                buttons = packet.Buttons; position = packet.Position; hasPosition = true;
                dx = packet.DeltaX; dy = packet.DeltaY; wheel = packet.Wheel; sequence++;
            }
            var result = State(dx, dy, wheel);
            releases = 0;
            return result;
        }
    }

    // Cursor reads never consume input or acknowledge a release. Device polling does that.
    internal PointerState Peek(long now)
    {
        lock (gate) { CheckClock(now); return State(0, 0, 0); }
    }

    internal void Stop(PointerStopReason why)
    {
        if (why == PointerStopReason.None) throw new ArgumentException("A cancellation needs a reason.");
        lock (gate) StopCore(why);
    }

    internal void ObserveGeometry(InputSurface current)
    {
        lock (gate) if (current != surface) StopCore(PointerStopReason.GeometryChanged);
    }

    private bool CheckClock(long now)
    {
        if (!active) return false;
        if (now < 0 || now > long.MaxValue - LeaseMs)
        { StopCore(PointerStopReason.InvalidInput); return false; }
        // Callers can capture their timestamp before waiting for this lock. An
        // older concurrent Peek/Poll must not falsely cancel a healthy stream.
        // Never let that timestamp turn the clock back or extend an old lease.
        lastClock = Math.Max(lastClock, now);
        if (lastClock >= leaseUntil || count > 0 && lastClock - queue[head].Packet.When > MaxQueuedAgeMs)
        { StopCore(PointerStopReason.LeaseExpired); return false; }
        return true;
    }

    private PointerState State(int dx, int dy, int wheel) =>
        new(active, hasPosition, surface, position, dx, dy, buttons, releases, wheel, sequence, reason) { Epoch = epoch };

    private void StopCore(PointerStopReason why)
    {
        if (!active) return; // Preserve an outstanding release and its original reason.
        releases |= buttons; buttons = offeredButtons = 0; head = count = 0; active = false;
        reason = why; sequence++;
    }
}
