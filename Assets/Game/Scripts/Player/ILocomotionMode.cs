namespace Mountain
{
    public enum MoveKind { Walk, Ski, Snowboard, Atv, Car, Snowmobile, Sled, Horse }

    /// <summary>
    /// One way of moving. Walking, skiing, snowboarding and driving implement it;
    /// another sport or vehicle can be added without rewriting the others.
    /// </summary>
    public interface ILocomotionMode
    {
        MoveKind Kind { get; }
        string DisplayName { get; }
        void Tick(RiderMotor motor, RiderInput input, float dt);
    }
}
