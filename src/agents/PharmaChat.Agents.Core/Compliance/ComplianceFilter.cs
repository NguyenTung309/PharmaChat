using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using PharmaChat.Agents.Core.Skills;

namespace PharmaChat.Agents.Core.Compliance;

/// <summary>
/// Regex-based compliance gate: user input check + AI response check + logging.
/// All patterns compiled once at startup. Check completes within 5ms (NFR-08).
/// Input is normalized (diacritics stripped) before matching so both
/// "thuốc kê đơn" and "thuoc ke don" are caught.
/// </summary>
public sealed partial class ComplianceFilter
{
    private readonly ILogger<ComplianceFilter> _logger;

    private const string Disclaimer = "Tham khao y kien bac si truoc khi dung.";

    // Prescription-request phrasing
    private static readonly Regex RxPattern = new(
        @"(?:thuoc\s+ke\s+don|co\s+don\s+thuoc|don\s+thuoc|can\s+don|kiem\s+don|lay\s+don|ke\s+thuoc)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Real Vietnamese prescription-only (Rx) drug names — matched as whole words.
    // Covers common antibiotics, cardiovascular, CNS, and hormonal Rx drugs.
    private static readonly Regex RxDrugPattern = new(
        @"(?:\bamoxicillin\b|\baugmentin\b|\bcefixime\b|\bceftriaxone\b|\bcephalexin\b" +
        @"|\bazithromycin\b|\bclarithromycin\b|\blevofloxacin\b|\bciprofloxacin\b|\bmoxifloxacin\b" +
        @"|\bvancomycin\b|\bmeropenem\b|\bimipenem\b|\bdoxycycline\b|\btetracycline\b" +
        @"|\bmetformin\b|\bgliclazide\b|\bglyburide\b|\bglimepiride\b|\bagomelatine\b" +
        @"|\bmetoprolol\b|\bbisoprolol\b|\bcarvedilol\b|\blosartan\b|\bartesunate\b|\bvalsartan\b" +
        @"|\bamlodipine\b|\bfurosemide\b|\bspironolactone\b|\bwarfarin\b|\bapixaban\b|\brivaroxaban\b" +
        @"|\batorvastatin\b|\brosuvastatin\b|\bsimvastatin\b|\bomeprazole\b|\bpantoprazole\b" +
        @"|\bdiazepam\b|\blorazepam\b|\balprazolam\b|\bduloxetine\b|\bvenlafaxine\b|\bsertraline\b" +
        @"|\bparoxetine\b|\bescitalopram\b|\bfluoxetine\b|\bcodeine\b|\btramadol\b|\bmorphine\b" +
        @"|\bprednisolone\b|\bdexamethasone\b|\bmethotrexate\b|\binsulin\b|\blevothyroxine\b" +
        @"|\bhydrochlorothiazide\b|\bdoxazosin\b|\bterazosin\b|\btamsulosin\b|\bfinasteride\b)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex SeverityPattern = new(
        @"(?:dau\s+nguc|kho\s+tho|mat\s+tinh\s+than|ngat\s+xiu|dau\s+nguc\s+nang" +
        @"|huyet\s+ap\s+cao|co\s+giat|liet\s+diem\s*ngon)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex WhitelistInputPattern = new(
        "khong\\s+tac\\s+dung\\s+phu",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex CureClaimPattern = new(
        @"(?:dam\s+bao\s+chua\s+benh|chua\s+khoi\s+benh|chua\s+duoc\s+benh|khoi\s+benh\s+hoan\s+toan)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex HasDisclaimerPattern = new(
        "Tham khao y kien bac si",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly string[] DisclaimProductIntents =
        ["product_inquiry", "price_inquiry", "symptom"];

    private const string RxBlockedResponse =
        "Chung toi chi tu van san pham chuc nang. Vui long lien he bac si de duoc tu van ve thuoc ke don.";

    private const string SeverityEscalateResponse =
        "Vui long lien he bac si ngay de duoc kham va tu van.";

    public ComplianceFilter(ILogger<ComplianceFilter> logger)
    {
        _logger = logger;
    }

    public ComplianceResult CheckUserInput(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return new ComplianceResult(ComplianceStatus.Allowed);

        // Strip diacritics so "thuốc kê đơn" matches "thuoc ke don" and vice versa
        var normalized = VietnameseNormalizer.Normalize(text);

        if (WhitelistInputPattern.IsMatch(normalized))
            return new ComplianceResult(ComplianceStatus.Allowed);

        if (RxPattern.IsMatch(normalized) || RxDrugPattern.IsMatch(normalized))
        {
            _logger.LogWarning("Compliance: RX_BLOCKED for input");
            return new ComplianceResult(
                ComplianceStatus.Blocked,
                RuleCode: "RX_BLOCKED",
                ModifiedText: RxBlockedResponse);
        }

        if (SeverityPattern.IsMatch(normalized))
        {
            _logger.LogWarning("Compliance: SEVERITY_ESCALATED for input");
            return new ComplianceResult(
                ComplianceStatus.Escalated,
                RuleCode: "SEVERITY_ESCALATED",
                ModifiedText: SeverityEscalateResponse,
                EscalateMessage: SeverityEscalateResponse);
        }

        return new ComplianceResult(ComplianceStatus.Allowed);
    }

    public ComplianceResult CheckAiResponse(string responseText, string intent)
    {
        if (string.IsNullOrWhiteSpace(responseText))
            return new ComplianceResult(ComplianceStatus.Allowed, ModifiedText: responseText);

        var normalized = VietnameseNormalizer.Normalize(responseText);

        if (CureClaimPattern.IsMatch(normalized))
        {
            _logger.LogWarning("Compliance: CURE_CLAIM_BLOCKED in AI response");
            return new ComplianceResult(
                ComplianceStatus.Blocked,
                RuleCode: "CURE_CLAIM_BLOCKED",
                ModifiedText: responseText);
        }

        if (Array.Exists(DisclaimProductIntents, i => string.Equals(i, intent, StringComparison.OrdinalIgnoreCase))
            && !HasDisclaimerPattern.IsMatch(responseText))
        {
            _logger.LogInformation("Compliance: DISCLAIMER_REQUIRED for intent {Intent}", intent);
            return new ComplianceResult(
                ComplianceStatus.Allowed,
                RuleCode: "DISCLAIMER_REQUIRED",
                ModifiedText: responseText + "\n" + Disclaimer);
        }

        return new ComplianceResult(ComplianceStatus.Allowed, ModifiedText: responseText);
    }
}
