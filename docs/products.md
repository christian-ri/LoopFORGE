# Product data specification

[products.json](../examples/products.json) exercises the v1 JSON importer in `Design.Explore`. The schema is a bounded radiator curve, room constraints and a single group of candidate pipe bores. No third-party data are bundled.

| Record | Fields and semantics |
| --- | --- |
| Metadata | schemaVersion = 1, products, rooms, sizePipes, options, maxVelocityMS, maxGradientPaM, currency |
| Radiator | unique id, model, nullable manufacturer, revision, origin, license, verification, nullable familyKey. The collection implies the radiator category. |
| Curve | ratedW at ratedExcessK, exponent, minExcessK and maxExcessK. The arithmetic mean excess is in K. No extrapolation. |
| Geometry | widthM and heightM. Each room references an emitter and provides roomK, room name, clearWidthM and clearHeightM after clearance deductions. |
| Options | diameterM is bore in metres, costPerM is material cost in the supplied currency. Each alternative replaces the same identified pipe group. Other pipe data stay fixed. |

Verification is a supplier declaration of `synthetic`, `user`, `unverified` or `verified`. A string alone cannot authenticate a dataset. Production import requires a source digest, revision date, redistribution decision, responsible reviewer, verification evidence and expiry. Unknown or estimated data must be held separately pending explicit review. Synthetic example sizes are for testing only.

Product properties, scenario inputs and calculated results remain separate. The screening law does not model connection-specific corrections, dual-fuel operation, valve compatibility or installation clearances beyond the supplied envelope. A declared resistancePaS2M6 triggers a hydraulic re-solve. Missing resistance retains the network assumption.

The products command admits an explicit SI CSV header or an equivalent XML root radiators with schemaVersion="1" and flat radiator attributes. External entities and DTDs are disabled. The evidence file binds exact bytes and use permissions. Invalid rows are quarantined. [Synthetic CSV](../examples/radiators.csv) contains a negative record to demonstrate rejection. Stage results before placing reviewed records in a catalog with effectiveDate.

For future VDI 3805, workbook, API and family adapters, stage imports in quarantine. Validate units, dimensions, authorized use, duplicate identifiers and ranges. Store source hashes and interpolation policies, retain rejected rows and output a versioned canonical dataset. Avoid executable workbook content and external XML references. Test monotonicity and vector-valued interpolation against licensed independent curves before promoting any record.
