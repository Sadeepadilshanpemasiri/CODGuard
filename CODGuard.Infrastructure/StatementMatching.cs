using CODGuard.Core;

namespace CODGuard.Infrastructure;

internal sealed class StatementMatcher
{
    private readonly Dictionary<string,Shipment[]> tracking;
    private readonly Dictionary<string,Shipment[]> orderReferences;
    private readonly Dictionary<string,Shipment[]> suffixes;
    private readonly IReadOnlyDictionary<long,long> corrections;
    private readonly long tolerance;

    public StatementMatcher(IEnumerable<Shipment> shipments,IReadOnlyDictionary<long,Order> orders,IReadOnlyDictionary<long,long> corrections,long tolerance)
    {
        var list=shipments.ToList();
        tracking=list.Where(s=>ReconciliationRules.Tracking(s.TrackingNumber).Length>0)
            .GroupBy(s=>ReconciliationRules.Tracking(s.TrackingNumber)).ToDictionary(g=>g.Key,g=>g.ToArray());
        orderReferences=list.SelectMany(s=>new[]{orders[s.OrderId].OrderNumber,orders[s.OrderId].ImportReference}
            .Select(ReconciliationRules.Reference).Where(r=>r.Length>0).Distinct().Select(r=>(Reference:r,Shipment:s)))
            .GroupBy(x=>x.Reference).ToDictionary(g=>g.Key,g=>g.Select(x=>x.Shipment).DistinctBy(s=>s.Id).ToArray());
        suffixes=list.Select(s=>(Key:ReconciliationRules.Tracking(s.TrackingNumber),Shipment:s)).Where(x=>x.Key.Length>=6)
            .GroupBy(x=>x.Key[^6..]).ToDictionary(g=>g.Key,g=>g.Select(x=>x.Shipment).ToArray());
        this.corrections=corrections;this.tolerance=tolerance;
    }
    public void Match(StatementRecord entry)
    {
        if(entry.State=="Invalid")return;
        var identifiers=new[]{ReconciliationRules.Tracking(entry.Tracking),ReconciliationRules.Tracking(entry.Waybill)}.Where(s=>s.Length>0).Distinct().ToArray();
        var exact=identifiers.SelectMany(id=>tracking.GetValueOrDefault(id,[])).DistinctBy(s=>s.Id).ToArray();
        var byReference=orderReferences.GetValueOrDefault(ReconciliationRules.Reference(entry.ExternalReference),[]);
        var candidates=exact.Concat(byReference).DistinctBy(s=>s.Id).ToArray();
        if(exact.Length>1||(exact.Length==1&&byReference.Length>0&&!byReference.Any(s=>s.Id==exact[0].Id)))
        {
            Set(entry,"Ambiguous","Tracking or supplied order reference identifies conflicting shipments.",candidates,null,true);
        }
        else if(exact.Length==1)Set(entry,"Exact tracking","Same courier and one exact normalized tracking/waybill match.",exact,exact[0],false);
        else if(byReference.Length==1)Set(entry,"Verified order reference","Same courier and one stored order number/import reference match.",byReference,byReference[0],false);
        else if(byReference.Length>1)Set(entry,"Ambiguous","Stored order reference identifies multiple shipments.",byReference,null,true);
        else
        {
            var suggestions=identifiers.Where(id=>id.Length>=6).SelectMany(id=>suffixes.GetValueOrDefault(id[^6..],[])).DistinctBy(s=>s.Id).Take(10).ToArray();
            Set(entry,suggestions.Length>0?"Suggested":"Unmatched",suggestions.Length>0?"Tracking suffix resembles stored references; review is required.":"No exact tracking or verified order reference for the selected courier.",suggestions,null,true);
        }
        if(entry.StatementType!=ReconciliationRules.Collection)
        {
            var identity=entry.ProposedShipmentId is long id?$"SHIP:{id}":identifiers.FirstOrDefault()??ReconciliationRules.Reference(entry.ExternalReference);
            entry.PaymentKey=StatementFiles.Hash(entry.StatementType,entry.NormalizedTransactionReference,identity);
        }
        if(entry.StatementType==ReconciliationRules.Adjustment)
        {
            entry.RequiresReview=true;entry.MatchReason+=" Signed remittance adjustment requires manual review.";
        }
        if(entry.StatementType==ReconciliationRules.Collection&&entry.NetMinor.HasValue)
        {
            entry.RequiresReview=true;entry.MatchReason+=" Collection reports do not create remittance totals; verify statement type.";
        }
    }
    private void Set(StatementRecord r,string kind,string reason,Shipment[] candidates,Shipment? match,bool review)
    {
        r.MatchKind=kind;r.MatchReason=reason;r.CandidateIds=string.Join(",",candidates.Take(30).Select(s=>s.Id));
        r.ProposedShipmentId=match?.Id;r.RequiresReview=review;
        if(match is null)return;
        if(r.DeliveryStatus.Length>0&&!string.Equals(r.DeliveryStatus,match.Status,StringComparison.OrdinalIgnoreCase))
        {
            r.RequiresReview=true;r.MatchReason+=" Delivery status differs from the saved shipment.";
        }
        if(r.CodMinor is long cod && Math.Abs((decimal)cod-match.CodAmountMinor)>tolerance)
        {
            r.RequiresReview=true;r.MatchReason+=" Reported COD differs from the saved COD.";
        }
        var e=ReconciliationRules.Expected(match,corrections.GetValueOrDefault(match.Id));
        if(UnexpectedFees(r,match,e,tolerance)>tolerance)
        {
            r.RequiresReview=true;r.MatchReason+=" Reported deductions require verification.";
        }
        if(r.StatementType==ReconciliationRules.Remittance&&r.NetMinor is long net)
        {
            if(Math.Abs((decimal)net-e.NetMinor)>tolerance)
            {
                r.RequiresReview=true;
                r.MatchReason+=" Reported remittance differs from the full expected remittance (an installment is possible).";
            }
            if(r.CodMinor is long collected && r.DeliveryFeeMinor is long delivery && r.ReturnFeeMinor is long returned &&
                r.CodFeeMinor is long fee && r.OtherDeductionMinor is long other && Math.Abs((decimal)collected-delivery-returned-fee-other-net)>tolerance)
            {
                r.RequiresReview=true;
                r.MatchReason+=" Supplied COD and deductions do not reconcile to the stated net (review installment or adjustment).";
            }
        }
    }

    internal static long UnexpectedFees(StatementRecord r,Shipment s,ExpectedSettlement expected,long tolerance)
    {
        // Compare provided deducted fee fields to configured withheld amounts, never infer missing fields as zero.
        long difference=0;
        checked
        {
            void Compare(long? reported,long target)
            {
                if(reported is long value && Math.Abs((decimal)value-target)>tolerance)
                    difference+=checked((long)Math.Abs((decimal)value-target));
            }
            Compare(r.DeliveryFeeMinor,s.DeductDeliveryFee?expected.DeliveryFeeMinor:0);
            Compare(r.ReturnFeeMinor,s.DeductReturnFee?expected.ReturnFeeMinor:0);
            Compare(r.CodFeeMinor,s.DeductCodFee?expected.CodFeeMinor:0);
            Compare(r.OtherDeductionMinor,0);
        }
        return difference;
    }
}

