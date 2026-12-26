namespace LoopForge.Core;

// PHY-002. Provenance attaches to an input value, never to engineering or site approval.
public enum EvidenceStatus { Assumed, Sourced, Reviewed }
public sealed record EvidenceMark(string Path,string Fingerprint,EvidenceStatus Status,string Source,
    string? Reviewer,DateTimeOffset RecordedAt);

public enum ResidentialForm { IndividualMeasure, NewEfficiencyHouse, RenovatedEfficiencyHouse }
public sealed record ProcedureBInputs(ResidentialForm? Form=null,string? Applicant=null,string? Address=null,
    string? SiteAddress=null,string? Contractor=null,bool? VesselChecked=null,double? FillPressureBar=null,
    bool? DifferentialController=null,string? ControllerDetails=null,string? Notes=null);
