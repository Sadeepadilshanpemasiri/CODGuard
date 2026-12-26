using System.Text.Json;
using CODGuard.Application;
using CODGuard.Core;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Infrastructure;

public sealed partial class BusinessOperations
{
    public IReadOnlyList<StatementMapping> Mappings(long courierId,string type)
    {
        using var db=Open();
        return db.StatementMappings.AsNoTracking().Where(x=>x.CourierCompanyId==courierId&&x.StatementType==type).OrderBy(x=>x.Name).ToList();
    }
    public void SaveMapping(long courierId,string type,string name,StatementSource source,IReadOnlyDictionary<string,int> mapping,string dateFormat)
    {
        StatementFiles.ValidateMapping(source,type,mapping,dateFormat);
        var selected=mapping.Where(p=>p.Value>=0).ToDictionary(p=>p.Key,p=>source.Table.Headers[p.Value]);
        Require(selected.Values.All(h=>source.Table.Headers.Count(x=>string.Equals(x,h,StringComparison.OrdinalIgnoreCase))==1),
            "Mapping profiles require unique mapped header names. Rename duplicate headers before saving the profile.");
        Write(db=>
        {
            var clean=Required(name,"Mapping name");
            Require(db.CourierCompanies.Any(x=>x.Id==courierId),"Select a courier.");
            var row=db.StatementMappings.SingleOrDefault(x=>x.CourierCompanyId==courierId&&x.StatementType==type&&x.Name==clean);
            if(row is null){row=new StatementMapping{CourierCompanyId=courierId,StatementType=type,Name=clean};db.StatementMappings.Add(row);}
            row.ColumnsJson=JsonSerializer.Serialize(new MappingProfileData(dateFormat,selected));row.UpdatedUtc=DateTime.UtcNow;
            db.SaveChanges();Audit(db,"StatementMapping",row.Id,"MappingSaved");return true;
        });
    }
    public static MappingProfileData ReadMapping(StatementMapping profile) =>
        JsonSerializer.Deserialize<MappingProfileData>(profile.ColumnsJson)??throw new ArgumentException("Mapping profile is invalid.");

    public StatementPreview Preview(StatementSource source,long courierId,string type,IReadOnlyDictionary<string,int> mapping,string dateFormat,CancellationToken cancellation=default)
    {
        using var db=Open();return Preview(db,source,courierId,type,mapping,dateFormat,cancellation);
    }

    private static StatementPreview Preview(GuardDbContext db,StatementSource source,long courierId,string type,IReadOnlyDictionary<string,int> mapping,string dateFormat,CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        StatementFiles.ValidateMapping(source,type,mapping,dateFormat);
        var courier=db.CourierCompanies.AsNoTracking().SingleOrDefault(x=>x.Id==courierId)??throw new ArgumentException("Select a courier.");
        var shipments=db.Shipments.AsNoTracking().Where(x=>x.CourierCompanyId==courierId).ToList();
        var matcher=Matcher(db,courier,shipments);
        var prior=db.StatementRecords.AsNoTracking().Where(x=>x.CourierCompanyId==courierId&&x.State!="Invalid"&&x.State!="Duplicate")
            .Select(x=>new{x.Fingerprint,x.PaymentKey}).ToList();
        var fingerprints=prior.Select(x=>x.Fingerprint).ToHashSet(StringComparer.Ordinal);
        var payments=prior.Where(x=>x.PaymentKey!="").Select(x=>x.PaymentKey).ToHashSet(StringComparer.Ordinal);
        var rows=new List<StatementRecord>(source.Table.Rows.Count);
        foreach(var input in source.Table.Rows)
        {
            cancellation.ThrowIfCancellationRequested();
            var row=StatementFiles.Parse(input,courierId,type,mapping,dateFormat);
            matcher.Match(row);
            if(row.State!="Invalid")
            {
                if(!fingerprints.Add(row.Fingerprint)||(row.PaymentKey.Length>0&&!payments.Add(row.PaymentKey)))
                {
                    row.State="Duplicate";row.RequiresReview=true;
                    row.MatchReason+=" Duplicate source record or payment transaction for this shipment; review the original entry.";
                }
            }
            rows.Add(row);
        }
        var matched=rows.Where(x=>x.ProposedShipmentId.HasValue).Select(x=>x.ProposedShipmentId!.Value).ToHashSet();
        return new(source,courierId,type,new Dictionary<string,int>(mapping),dateFormat,rows,
            db.StatementBatches.Any(x=>x.Fingerprint==source.Fingerprint),
            shipments.Count(x=>x.Status=="Delivered"&&!matched.Contains(x.Id)));
    }
    private static StatementMatcher Matcher(GuardDbContext db,CourierCompany courier,IReadOnlyList<Shipment> shipments)
    {
        var orders=db.Orders.AsNoTracking().Where(o=>db.Shipments.Any(s=>s.CourierCompanyId==courier.Id&&s.OrderId==o.Id)).ToDictionary(x=>x.Id);
        var corrections=db.ExpectedAdjustments.AsNoTracking().Where(x=>db.Shipments.Any(s=>s.CourierCompanyId==courier.Id&&s.Id==x.ShipmentId)).GroupBy(x=>x.ShipmentId)
            .Select(g=>new{Id=g.Key,Amount=g.Sum(x=>x.AmountMinor)}).ToDictionary(x=>x.Id,x=>x.Amount);
        return new(shipments,orders,corrections,courier.SettlementToleranceMinor);
    }
    public long ImportStatement(StatementPreview preview,CancellationToken cancellation=default) => Write(db=>
    {
        Require(!db.StatementBatches.Any(x=>x.Fingerprint==preview.Source.Fingerprint),"This file has already been imported. Open its original batch.");
        // Reparse and rematch the immutable preview snapshot against the current workspace inside the write transaction.
        var current=Preview(db,preview.Source,preview.CourierId,preview.StatementType,preview.Mapping,preview.DateFormat,cancellation);
        Require(current.Records.Count>0,"Statement has no data rows.");
        var batch=new StatementBatch{CourierCompanyId=current.CourierId,StatementType=current.StatementType,FileName=current.Source.FileName,
            Fingerprint=current.Source.Fingerprint,FileBytes=current.Source.FileBytes,HeadersJson=JsonSerializer.Serialize(current.Source.Table.Headers),
            MappingJson=JsonSerializer.Serialize(new{current.Mapping,current.DateFormat})};
        db.StatementBatches.Add(batch);db.SaveChanges();
        foreach(var row in current.Records)row.StatementBatchId=batch.Id;
        db.StatementRecords.AddRange(current.Records);db.SaveChanges();Audit(db,"StatementBatch",batch.Id,"StatementImported");
        return batch.Id;
    },cancellation);
    public IReadOnlyList<BatchRow> Batches(long? courierId=null)
    {
        using var db=Open();
        var query=db.StatementBatches.AsNoTracking().AsQueryable();
        if(courierId is long courier)query=query.Where(x=>x.CourierCompanyId==courier);
        var batches=query.OrderByDescending(x=>x.Id).ToList();
        var ids=batches.Select(x=>x.Id).ToArray();
        var counts=db.StatementRecords.AsNoTracking().Where(x=>ids.Contains(x.StatementBatchId)).GroupBy(x=>new{x.StatementBatchId,x.State})
            .Select(g=>new{g.Key.StatementBatchId,g.Key.State,Count=g.Count()}).ToList().ToLookup(x=>x.StatementBatchId);
        var couriers=db.CourierCompanies.AsNoTracking().ToDictionary(x=>x.Id,x=>x.Name);
        return batches.Select(b=>new BatchRow(b.Id,b.FileName,couriers[b.CourierCompanyId],b.StatementType,b.ImportedUtc,
            counts[b.Id].Sum(x=>x.Count),counts[b.Id].Where(x=>x.State=="Approved").Sum(x=>x.Count),
            counts[b.Id].Where(x=>x.State=="Pending").Sum(x=>x.Count),
            counts[b.Id].Where(x=>x.State is not ("Approved" or "Pending")).Sum(x=>x.Count),b.Fingerprint,b.FileBytes)).ToList();
    }
    public IReadOnlyList<StatementRecord> StatementRows(long batchId)
    {
        using var db=Open();return db.StatementRecords.AsNoTracking().Where(x=>x.StatementBatchId==batchId).OrderBy(x=>x.SourceRow).ToList();
    }
    public IReadOnlyList<StatementDecision> Decisions(long rowId)
    {
        using var db=Open();return db.StatementDecisions.AsNoTracking().Where(x=>x.StatementRecordId==rowId).OrderByDescending(x=>x.Id).ToList();
    }
    public IReadOnlyList<ShipmentChoice> ShipmentChoices(long? courierId=null)
    {
        using var db=Open();
        var query=db.Shipments.AsNoTracking().AsQueryable();
        if(courierId is long courier)query=query.Where(x=>x.CourierCompanyId==courier);
        return (from s in query join o in db.Orders.AsNoTracking() on s.OrderId equals o.Id orderby s.TrackingNumber
            select new ShipmentChoice(s.Id,s.CourierCompanyId,s.TrackingNumber,o.OrderNumber,s.Status,s.CodAmountMinor,s.DeliveredUtc!=null)).ToList();
    }

    public void ApproveStatement(long recordId,long shipmentId,string reason) => Write(db=>
    {
        var row=db.StatementRecords.Single(x=>x.Id==recordId);
        var shipment=db.Shipments.SingleOrDefault(x=>x.Id==shipmentId)??throw new ArgumentException("Select a shipment.");
        Approve(db,row,shipment,Required(reason,"Approval reason"));
        db.SaveChanges();return true;
    });
    private static void Approve(GuardDbContext db,StatementRecord row,Shipment shipment,string reason,
        HashSet<(string Type,string Reference,long Shipment)>? approvedKeys=null)
    {
        Require(row.State is "Pending" or "Rejected" or "Reversed","Only reviewed, valid pending or reversed records can be approved.");
        Require(row.ValidationError.Length==0&&row.State!="Duplicate","Duplicate or invalid source records cannot create remittances.");
        Require(shipment.CourierCompanyId==row.CourierCompanyId,"Shipment belongs to a different courier.");
        if(row.StatementType!=ReconciliationRules.Collection)
        {
            var unique=approvedKeys is not null
                ?approvedKeys.Add((row.StatementType,row.NormalizedTransactionReference,shipment.Id))
                :!db.StatementRecords.Any(x=>x.Id!=row.Id&&x.State=="Approved"&&x.CourierCompanyId==row.CourierCompanyId&&x.StatementType==row.StatementType&&
                    x.NormalizedTransactionReference==row.NormalizedTransactionReference&&x.MatchedShipmentId==shipment.Id);
            Require(unique,"An approved entry already records this transaction for that shipment.");
        }
        Decide(db,row,"Approved",shipment.Id,reason);
    }
    private static void Decide(GuardDbContext db,StatementRecord row,string state,long? shipmentId,string reason)
    {
        db.StatementDecisions.Add(new StatementDecision{StatementRecordId=row.Id,PreviousState=row.State,State=state,ShipmentId=shipmentId,Reason=reason});
        row.State=state;row.MatchedShipmentId=shipmentId;
    }
    public int ApproveBatch(long batchId,string reason) => Write(db=>
    {
        var clean=Required(reason,"Batch approval reason");
        var batch=db.StatementBatches.Single(x=>x.Id==batchId);
        var rows=db.StatementRecords.Where(x=>x.StatementBatchId==batchId&&x.State=="Pending"&&!x.RequiresReview&&x.ProposedShipmentId!=null).ToList();
        Require(rows.Count>0,"No unambiguous, review-free pending matches in this batch.");
        var courier=db.CourierCompanies.Single(x=>x.Id==batch.CourierCompanyId);
        var shipments=db.Shipments.AsNoTracking().Where(x=>x.CourierCompanyId==courier.Id).ToList();
        var byId=shipments.ToDictionary(x=>x.Id);
        var matcher=Matcher(db,courier,shipments);
        var originals=db.StatementRecords.AsNoTracking().Where(x=>x.StatementBatchId==batchId&&x.State=="Pending"&&!x.RequiresReview&&x.ProposedShipmentId!=null).ToDictionary(x=>x.Id);
        var keys=db.StatementRecords.AsNoTracking().Where(x=>x.CourierCompanyId==courier.Id&&x.State=="Approved"&&x.StatementType!=ReconciliationRules.Collection&&x.MatchedShipmentId!=null)
            .Select(x=>new{x.StatementType,x.NormalizedTransactionReference,x.MatchedShipmentId}).AsEnumerable()
            .Select(x=>(x.StatementType,x.NormalizedTransactionReference,x.MatchedShipmentId!.Value)).ToHashSet();
        // Check all proposed matches against current shipment data before committing any decision.
        foreach(var row in rows)
        {
            var detached=originals[row.Id];matcher.Match(detached);
            Require(detached.ProposedShipmentId==row.ProposedShipmentId&&!detached.RequiresReview,"A shipment or its expected terms changed. Review the batch manually.");
            Approve(db,row,byId[row.ProposedShipmentId!.Value],clean,keys);
        }
        db.SaveChanges();Audit(db,"StatementBatch",batchId,"BatchApproved");return rows.Count;
    });
    public void RejectStatement(long id,string reason) => Write(db=>
    {
        var row=db.StatementRecords.Single(x=>x.Id==id);
        Require(row.State is "Pending" or "Reversed","Only pending or reversed records may be rejected.");
        Decide(db,row,"Rejected",row.MatchedShipmentId,Required(reason,"Rejection reason"));return true;
    });
    public void ReverseStatement(long id,string reason) => Write(db=>
    {
        var row=db.StatementRecords.Single(x=>x.Id==id);Require(row.State=="Approved","Only an approved statement record can be reversed.");
        Decide(db,row,"Reversed",row.MatchedShipmentId,Required(reason,"Reversal reason"));return true;
    });
    public int ReverseBatch(long batchId,string reason) => Write(db=>
    {
        var clean=Required(reason,"Batch reversal reason");
        var rows=db.StatementRecords.Where(x=>x.StatementBatchId==batchId&&x.State=="Approved").ToList();
        Require(rows.Count>0,"No approved records to reverse.");
        foreach(var row in rows)Decide(db,row,"Reversed",row.MatchedShipmentId,clean);
        Audit(db,"StatementBatch",batchId,"BatchReversed");return rows.Count;
    });
}

