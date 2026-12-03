using PharmaChat.Domain.Common;

namespace PharmaChat.Domain.Orders;

public sealed class BankSettings : ITenantOwned
{
    public Guid TenantId { get; set; }
    public string BankBin { get; set; } = "";
    public string BankName { get; set; } = "";
    public string AccountNumber { get; set; } = "";
    public string AccountName { get; set; } = "";
    public DateTimeOffset UpdatedAt { get; set; }

    public static string? Validate(string? bin, string? bank, string? account, string? name)
    {
        if (string.IsNullOrWhiteSpace(bin)) return "bank_bin_required";
        if (bin.Length != 6 || !Digits(bin)) return "bank_bin_invalid";
        if (string.IsNullOrWhiteSpace(bank)) return "bank_name_required";
        if (bank.Length > 128 || bank.Any(char.IsControl)) return "bank_name_invalid";
        if (string.IsNullOrWhiteSpace(account)) return "bank_account_number_required";
        // App bound only; provider-specific validation belongs to the later VietQR integration.
        if (account.Length > 34 || !Digits(account)) return "bank_account_number_invalid";
        if (string.IsNullOrWhiteSpace(name)) return "bank_account_name_required";
        return name.Length > 128 || name.Any(char.IsControl) ? "bank_account_name_invalid" : null;
    }
    private static bool Digits(string value) => value.All(c => c is >= '0' and <= '9');
}
