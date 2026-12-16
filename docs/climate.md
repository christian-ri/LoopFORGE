# German location and design climate

## Planner workflow

1. Open a building project and choose **Eingaben → Standort bearbeiten**. Enter the five-digit German postal code, including any leading zero.
2. Select **Klimadaten anhand der PLZ abrufen** when the installation has a configured BWP connection. Check the returned main locality and design outdoor temperature. Select **Übernehmen** to apply them and invalidate earlier results.
3. Save the project. Its `.lpfg` contains the selected temperature, postal code, reference, retrieval time in UTC and any annual mean temperature or reference altitude returned by BWP. The project reopens and calculates offline. The JSON result and HTML report retain the source. Editing the postal code or country clears the previous climate fields.
4. For a different source or a correction, use **Klimawert manuell bearbeiten**, enter the temperature and enter the source or reason. Leave the provisional marker set for assumptions. If the service is unavailable or unconfigured, use the public map or a separately documented reference. Values entered by hand have manual provenance.

The calculation uses the selected outdoor temperature. The annual mean and reference altitude are informational fields. Ground temperature is a separate, editable input. The preview has no automatic height, thermal inertia or microclimate correction. Forecasts, current readings and historical annual minima have different definitions from the design outdoor temperature.

## Deployment and failure handling

The desktop installation can receive an authorized BWP bearer credential in its process environment as `LOOPFORGE_BWP_TOKEN`. An administrator provisions the credential under the terms agreed with BWP. The planner has no credential field. The preview provides neither an installation-wide secret nor a hosted credential service. Launching the application with an unconfigured process environment leaves manual entry and offline replay available.

The application sends a JSON POST containing `zipCode` to the fixed [BWP climate endpoint](https://api.waermepumpe.de/documentation/climate), using the header specified in the [BWP API documentation](https://api.waermepumpe.de/documentation). No room data, street address or project model is submitted. The app does not cache credentials in settings, reports or project files. Requests use a ten-second timeout. The response has to contain the requested postal code, locality and numeric design temperature within the engine's accepted temperature range. Missing or rejected responses leave the project untouched. The integration does not infer a temperature from a nearby postal code.

The Revit 2027 prototype and CLI use the climate snapshot from the project through the shared calculation core. They currently do not call the BWP service.

## Source and redistribution decision

The [BWP Climate Map](https://www.waermepumpe.de/werkzeuge/klimakarte/) identifies its default design temperatures as values from DIN/TS 12831-1:2020-04 and documents postal areas without entries. Access to the map and API documentation establishes neither bulk redistribution permission nor commercial integration terms. Before general deployment, obtain explicit terms for access, rates, retention, redistribution and service changes. A licensed local dataset or an operator-provisioned connection could remove credential setup from the planner experience. No national climate dataset is distributed with this preview.

[DWD TRY source grids](https://opendata.dwd.de/climate_environment/CDC/grids_germany/hourly/Project_TRY/) contain meteorological fields. A DWD-based alternative would need a documented period and design statistic, grid-to-PLZ mapping with elevation rules, redistribution review and independent comparison to authoritative German reference cases. No DWD observations are substituted for missing design temperatures.
