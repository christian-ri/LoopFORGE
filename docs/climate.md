# German location and design climate

## Planner workflow

1. Under **Eingaben → Standort bearbeiten**, enter the exact five-digit German postal code.
2. Use **Klimawert offline suchen**. The app includes 10,814 results from the mepbau climate dataset version `1-64bcc3f1`. Its German design temperatures are derived from DWD data. They stay marked provisional because they can differ from the DIN tables. There is no regional fallback or network call.
3. Review the locality and temperature and choose **Übernehmen**. The project stores the selected value, source and version with the annual mean, reference altitude and source method where available. Prior calculation results are invalidated. Changing the postal code or country clears the previous climate fields.
4. For a documented manual value, choose **Klimawert manuell bearbeiten** or enter the value directly. The BWP climate map remains available for lookup. **BWP online abrufen** is available in installations with managed API access. BWP responses continue to retain retrieval time in UTC.

Only the selected outdoor temperature feeds the calculation. The annual mean and reference altitude are informational. Ground temperature is separate. This version has no automatic height, thermal inertia or microclimate correction.

## Deployment and failure handling

The desktop installation can receive an authorized BWP bearer credential in its process environment as `LOOPFORGE_BWP_TOKEN`. An administrator provisions the credential under the terms agreed with BWP. The planner has no credential field. The preview provides neither an installation-wide secret nor a hosted credential service. Launching the application with an unconfigured process environment leaves manual entry and offline replay available.

The application sends a JSON POST containing `zipCode` to the fixed [BWP climate endpoint](https://api.waermepumpe.de/documentation/climate), using the header specified in the [BWP API documentation](https://api.waermepumpe.de/documentation). No room data, street address or project model is submitted. The app does not cache credentials in settings, reports or project files. Requests use a ten-second timeout. The response has to contain the requested postal code, locality and numeric design temperature within the engine's accepted temperature range. Missing or rejected responses leave the project untouched. The integration does not infer a temperature from a nearby postal code.

The Revit 2027 prototype and CLI use the climate snapshot from the project through the shared calculation core. They currently do not call the BWP service.

## Sources and offline distribution

The [mepbau climate dataset](https://mepbau.com/loesungen/heizlast/norm-aussentemperatur) is published under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Its publisher reports comparison with 58 published reference values, with a maximum deviation of 1.9 K in that comparison. It is an alternative input for screening and gives no DIN-conformity claim. This preview distributes the decoded exact-postcode data and the [complete attribution notice](../data/climate/ATTRIBUTION.txt). Release builds include the TSV, attribution and module hashes under Notices.

To reproduce the copy, use the public module URLs and hashes recorded with the data snapshot. Run `python3 scripts/import_mepbau_climate.py <download-directory> <output.tsv>` and compare the resulting checksum and rows. The importer accepts the pinned public data modules as input and evaluates no JavaScript. Version changes are reviewed before inclusion. The app uses the embedded copy and has no automatic dataset updater.

The [BWP Climate Map](https://www.waermepumpe.de/werkzeuge/klimakarte/) identifies its default design temperatures as DIN/TS 12831-1:2020-04 values. BWP API access remains optional. No BWP table is bundled.

The [DWD TRY source grids](https://opendata.dwd.de/climate_environment/CDC/grids_germany/hourly/Project_TRY/) contain meteorological fields. The bundled derived dataset makes a separate LoopFORGE national raster processing pipeline unnecessary for the preview. Any future independent DWD derivation requires validated postcode mapping, an explicit climate reference period and independent reference checks.
