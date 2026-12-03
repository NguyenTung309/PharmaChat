using System.Globalization;

namespace PharmaChat.Domain.Orders;

public sealed record PaymentInstructionSnapshot(string OrderCode, string AmountVnd, string BankBin, string BankName,
    string AccountNumber, string AccountName, string TransferDescription)
{
    public bool IsValid() => OrderCode is { Length: 28 } && OrderCode.StartsWith("PC", StringComparison.Ordinal) &&
        OrderCode.Skip(2).All(c => "0123456789ABCDEFGHJKMNPQRSTVWXYZ".Contains(c)) && TransferDescription == OrderCode &&
        long.TryParse(AmountVnd, NumberStyles.None, CultureInfo.InvariantCulture, out var amount) && amount > 0 &&
        amount.ToString(CultureInfo.InvariantCulture) == AmountVnd && BankSettings.Validate(BankBin, BankName, AccountNumber, AccountName) is null;
}
