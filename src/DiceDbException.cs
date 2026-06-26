namespace DiceDB;

public sealed class DiceDbException : Exception
{
    public DiceDbException(string message) : base(message) { }
    public DiceDbException(string message, Exception inner) : base(message, inner) { }
}
