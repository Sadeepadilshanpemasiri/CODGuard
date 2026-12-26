using CODGuard.Application;
using CODGuard.Infrastructure;

namespace CODGuard.Desktop;

public sealed record HelpTopic(string Title,string Body);
public sealed class HelpPage(BusinessOperations service,Action changed,ILocalLog log):OperationPage(service,changed,log)
{
    public IReadOnlyList<HelpTopic> Topics {get;}=
    [
        Topic("Getting started","Set up the business profile, choose a language, and add the courier rates from your agreement."),
        Topic("Adding products","Open Products, save the SKU, price and cost, then record opening stock in Inventory."),
        Topic("Creating orders","Create a draft, add lines, reserve stock and dispatch the saved shipment."),
        Topic("Importing courier reports","In COD Reconciliation, select the courier and statement type, map the columns, preview and import."),
        Topic("Resolving reconciliation differences","Review ambiguous matches and deductions. Confirm bank credit separately in Money recovery."),
        Topic("Calculating profit","Open Profit Analytics, choose dates, and click a total to inspect the transactions."),
        Topic("Creating backups","Choose a backup directory and interval. Select encrypted backup for a password-protected copy."),
        Topic("Restoring data","Preview the backup, check the business and counts, and confirm restore. A safety copy will be saved."),
        Topic("Activating the software","Send your Device ID to the owner, then import the signed device license. Existing records, reports and backups remain available in read-only mode."),
        Topic("Troubleshooting","Check dates, filters and mappings. Review the diagnostic summary before sharing it.")
    ];
    private static HelpTopic Topic(string title,string body)=>new(UiText.Get(title),UiText.Get(body));
}
