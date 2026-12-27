namespace Nl2Sql.Core.Entities;

public class BudgetLedger
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public DateOnly Day { get; set; }
    public int InputTokens { get; set; }
    public int OutputTokens { get; set; }
    public int RequestCount { get; set; }
    public int ReservedTokens { get; set; }
}
