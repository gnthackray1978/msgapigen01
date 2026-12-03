# MSGAPI and MayflowerMewsings improvement plan

Working draft — updated 3 December 2026. Implemented work includes coordinate-action wording, place lookup, scoped/preserved coordinate updates, website Drive export, sample/results-file creation, preview and complete duplicate-list replacement. Export and authenticated website preview are verified live. A full duplicate-candidate run populated the app-owned Drive CSV with **145 representative groups / 322 person entries**; MSGAPI's live read-only preview validated the complete report. The control panel now implements the user's selected **Design 1** tabbed layout. The next small task is reviewing the redesigned control panel in the user's signed-in session. The assistant has performed no live duplicate-list replacement.

**Control panel Design 1 implemented, 2 December 2026:** MayflowerMewsings now separates **Imports, Duplicates, Places and Drive** into keyboard-accessible tabs. Live statistics replace placeholder values. Imported files have readable sizes/status labels, selected-row highlighting, an explicit selected-import summary and a file-actions menu. The three place-processing steps remain separate, preserve existing eligibility conditions and explain the selected-import/shared-cache scope. The existing matcher remains available under Duplicates.

The black/green Feedback console stays in a sticky right column on desktop and moves below the workspace on smaller screens. It can collapse and resize vertically; messages and filter settings survive tab switches and collapse. Successful operations now appear under Operations alongside CRUD messages, while errors remain visible. SignalR reconnect status is displayed, and the connection is stopped when the page unmounts. Drive maintenance controls move into a compact connection menu. Drive jobs, the results-file field and duplicate previews remain mounted across tab switches; existing authentication, ownership, preview-token and replacement requests are unchanged.

**UI validation:** the production website build, the new `node tests/control-panel.cjs` interaction checks and both existing MSGAPI-hosted website UI scripts passed. Isolated Chrome rendered the real compiled components at **1536, 820 and 390 pixels**, including the full 145-group report. All four tabs, keyboard navigation, Feedback collapse and the Drive connection menu passed without page overflow. Screenshots were inspected. Browser API requests were intercepted with simulated responses; no live upload, geocoding, deletion or duplicate replacement was performed. The local website returned HTTP 200 with the new stylesheet. A narrow Parcel transformer rule for `ControlPanel.css` avoids the inherited legacy PostCSS conflict without changing dependencies or other asset pipelines. The existing Browserslist and Material UI deprecation notices remain.

**Header and menu refinements:** the applications grid stays beside the Google account button. The control-panel title is centred across the full header, redundant left-hand controls are hidden on this page, and the account backdrop no longer overlaps the content below. The applications dialog uses a compact width and consistently padded rows while preserving selection and navigation. Real-component browser checks covered the header and dialog at desktop, tablet and mobile widths with simulated sign-in and API responses.

**Matching scope clarified:** the user requested generation of the actual candidate list and update of the app-owned results CSV. After inspecting the source CSVs, they observed that shared ancestors already appear as separate occurrences in their respective subtrees. Proceed with matching those separate rows under the existing three-column results contract; a new representation for one row belonging to multiple trees is deferred. Preserve one representative per exact combination of trees, chosen closest to the present.

## Outcome

Make imported genealogy data reliable and visible, then make selected records available to ChatGPT, and finally support reading and editing DNA segments in MayflowerMewsings.

Work on one small task at a time. Each task needs an observable finish before starting the next. The later phases are provisional, not implementation commitments.

## What the code already does

| Area | Evidence and current behaviour | Implication |
| --- | --- | --- |
| CSV entry point | `Mayflower.API/Controllers/PersonCsvController.cs`: authenticated `POST /data/persons/csv`, with the CSV as the request body. | Confirm the website calls this endpoint and the deployed version matches this checkout. |
| Subtree identity | `Mayflower.Core/Data/Imports/PersonCsvReader.cs`: requires CSV `SubTreeName`, trims it and assigns it to person `Origin`; leaves person `SubTreeName` null. Blank subtree names are currently accepted. | The requested person Origin mapping is already implemented here. Decide blank-name policy before changing validation. |
| Tree records | `Mayflower.Core/Data/Imports/PersonCsvImporter.cs`: publishes people and one TreeRecord per distinct Origin in the same transaction as TreeImport. TreeRecord.Name is the subtree name; PersonCount is counted from its people; CM is the first row's CmAmount converted to int; Located is false. | Verify deployment and existing imports before implementing more creation logic. CM rules remain to be confirmed. |
| Two meanings of Origin | CSV person Origin identifies the subtree. CSV TreeRecord.Origin is empty. The GED repository's `PopulateTreeRecordFromCache` derives geographic county information for tree records. | Do not assume TreeRecord.Origin should also contain the subtree name. |
| Person identifiers | Importer allocates database person IDs and remaps parents within each subtree. Missing parents become zero. | Preserve parent links when testing multiple subtrees with repeated CSV-local IDs. |
| Groups | Importer creates one TreeGroups row named after the uploaded file and maps every imported tree to it. `DNAAnalyseRepository.TreeList` uses TreeRecordMapGroup to find trees by group name; other analysis paths also load mappings. | Mappings have an active purpose. File grouping exists; original group membership lost from CSV is not reconstructed by it. |
| SubTreeName removal | Still referenced by importer staging, entity equality/hash code, Azure bulk copy, SQLite inserts and schema scripts. | Mapping to Origin is done; removing the column is a separate coordinated migration. Keep the CSV header unless deliberately changing the file contract. |
| Existing tests | `Mayflower.Tests/PersonCsvReaderTests.cs` checks Origin mapping. `PersonCsvImporterTests.cs` covers trees, groups, counts, parent remapping and rollback in opt-in disposable LocalDB. | Reuse these checks. Tests were inspected, not executed during this planning pass. |
| Documentation | `Mayflower.API/CSV_IMPORT.md` still says no trees/groups are generated, IDs are retained independently and missing parent references are retained. Its mapping table says both subtree fields are populated. | Reconcile this document with implementation after confirming intended behaviour. |
| Geocoding | `GeoCodeController` and `UpdatePlaceGeoData` already provide a place-cache update flow. The handler selects unknown places and handles success, zero results and quota responses. | Trace whether updates reach person coordinates before proposing another geocoding feature. |

The website's JSX upload code has been traced to `data/persons/csv`. Source inspection is supplemented by the user's database checks described below; the running API version has not been independently verified. Drive mirroring and segment capabilities have not yet had a dedicated code audit.

## Confirmed progress

On 30 November 2026, the user checked and reported that TreeRecord appears to be populated when new CSVs are imported. Treat new-import TreeRecord creation as working; no new implementation is currently needed. This does not establish whether older imports need repair or verify all counts, mappings and website display behaviour.

The user also confirmed that "Update County and Country fields of FTMPerson table" updates latitude/longitude. The location flow exists; clearer naming and targeted reliability improvements are needed. Their cache-query screenshot shows multiple Fen Stanton variants with populated latitudes, including a two-component `Fenstanton/Huntingdonshire` entry. Admission rules can skip new places, but do not prove an existing variant is absent. Exact matching to the CSV text and correctness of each cached location remain unverified.

## Optional diagnostic: prove one two-subtree import

Suggested size: one focused session of 30–45 minutes once the upload route and test environment are identified.

1. Trace the actual MayflowerMewsings upload action to its API endpoint and deployed version.
2. Use a tiny CSV in a development/test environment: two named subtrees with two people each. Reuse a local person ID across subtrees and include an in-tree parent reference.
3. Check the returned ImportId: one TreeImport, four people, correct person Origins, two TreeRecords with counts of two, one file group and two valid tree/group mappings. Check the parent points into the correct subtree.
4. Confirm both trees appear through the website's normal tree-list flow. Record any mismatch between stored data and UI results.
5. Save a short result with environment/version, expected versus actual counts and the next specific defect, if any.

**Finished means:** we can demonstrate where the website import goes and whether it creates and displays the two trees. If a defect prevents this, capture the reproducible failure and make that one defect the next task. No large-file reimports or historical backfill are needed to finish this check.

This diagnostic is available if an import defect appears; it is not a prerequisite for continuing the improvement work after the user's confirmation.

## Coordinate-update goal

Verify the existing manual missing-coordinate update flow using one known place, with coordinates persisted to FTMPersonView. The intended destination and control-panel trigger are now confirmed.

**Finished means:** the chosen place has the expected coordinates at the intended destination, with the path and result recorded. Keep a broader unresolved-place test as a follow-up.

Confirmed requirement: a CSV may supply coordinates or omit them. After import, the website must be able to resolve missing coordinates from the person's place name and persist them to the person records. Preserve coordinates supplied by the CSV. The user confirmed that this is manually triggered through the existing MayflowerMewsings control-panel option; automatic processing after upload is not required.

Additional source evidence:

- MayflowerMewsings `src/pages/controlpanel/GedOperations.jsx` already exposes location-processing actions, gated by import status.
- `POST /data/persons/locations` adds missing place-cache entries; `GeoCodeController` provides geocoding actions; `PUT /data/persons/locations` invokes `UpdatePersonLocations` to write person coordinates from the cache.
- Coordinate application now selects only missing location pairs in the authenticated user's selected import. Supplied CSV coordinates, explicitly supplied zero values and existing legacy coordinates are excluded from lookup and protected again in the SQL write. Primary and alternate locations are handled independently.

Recommended bounded verification: one test import with a person whose coordinates are supplied and a person whose coordinates are blank but whose place is resolvable. Finished means the missing coordinates persist after reload and the supplied coordinates remain unchanged. Record unresolved places without inventing coordinates. No application changes or update endpoints have been run during planning.

The website wiring has now been traced: `GedOperations.jsx` calls helpers in `data.jsx` for adding missing places, geocoding the cache, and applying coordinates to people. The last action is currently labelled "Update County and Country fields of FTMPerson table", but calls `PUT data/persons/locations`, which invokes coordinate updates. The wording hides the necessary final step.

## Coordinate verification and findings

The user has uploaded a CSV and tried "GeoCode Location entries". They report that it appeared to run but the inspected FTMPersonView records still have zero coordinates. Diagnosis below explains why this action alone does not populate people.

1. Note the uploaded ImportId and select that same import in the website control panel.
2. Before updating, record Id, ImportId, Location, Lat, Lng and LocationsCached for a few people with missing coordinates and at least one with supplied coordinates. CSV blanks currently become Lat=0, Lng=0 and LocationsCached=false; zero alone is not reliable evidence of a missing coordinate.
3. Run the existing location-processing action(s), noting which were used and any messages.
4. Rerun the same SQL selection. Check whether missing coordinates were filled and supplied coordinates stayed unchanged. Reload the website if checking a map.
5. Record the observed outcome here and choose a single follow-up only if needed.

**Finish:** before/after evidence for at least one missing-coordinate person and one supplied-coordinate person. If the import has no supplied coordinates, explicitly record that preservation remains unverified. A place that cannot be resolved is an acceptable recorded outcome, not a reason to guess coordinates.

The user has confirmed that the final control-panel action updates latitude/longitude. Subsequent lookup, scoping and preservation fixes have passed the focused tests described below; a live website check after rebuilding remains separate.

### Findings from the first manual test

1. **The clicked action only geocodes the place cache.** Website "GeoCode Location entries" calls `POST geocode/encode`, then `UpdatePlaceGeoData`, which writes `ukp.PlaceCache`. It does not call the person update handler. The local API log records a 30 November 2026 run ending "Update Finished" at 18:14:29 UTC; that message alone does not confirm successful results for each place.
2. **Applying to people is a separate, misleadingly named action.** "Update County and Country fields of FTMPerson table" calls `PUT data/persons/locations` and `UpdatePersonLocations`, which writes Lat/Lng to DNA.FTMPersonView.
3. **The screenshot's place names may be skipped before geocoding.** `PersonPlaceCache.Insert` only accepts places passing `PlaceNameFormatter.ValidateSupportedNation`: at least three slash-separated components and text containing England or Wales. A value such as `Fen Stanton/Huntingdonshire` fails this rule. This explains why a two-component place would not be added by "Adding missing locations"; its current cache presence still needs checking.
4. **The person update was broader than required — scoping and preservation now fixed.** It originally selected people across imports and wrote by Id alone. The handler now captures the authenticated user's selected import once, both person selection and SQL persistence filter by ImportId and UserId, and completion status uses that same scope. Supplied coordinate pairs are also protected as described below.
5. **A failed exact place match could return an unrelated place — now fixed.** `PlaceLookupCache.Search` previously returned the entry at the binary-search insertion position when a match was absent, except beyond the end of the list. It now returns null for a missing match or a blank formatted place. See regression validation below.
6. Geocoding processes up to 300 eligible shared cache entries, not necessarily the selected CSV's places. Entries must be unsearched, not marked bad, and have empty/null JSONResult. Thus a completed run is not evidence that the screenshot's places were processed.

**Completed read-only diagnostic:** the user ran the following query and shared results containing multiple cached Fen Stanton variants with coordinates. The initial symptom is explained by the separate cache-geocoding and person-application actions. Do not infer that every CSV spelling matches an appropriate cache row from this broad search.

```sql
SELECT [Id], [Name], [NameFormatted], [Lat], [Long],
       [Searched], [BadData], [Src]
FROM [ukp].[PlaceCache]
WHERE [Name] LIKE '%Fen%Stanton%'
   OR [NameFormatted] LIKE '%Fen%Stanton%';
```

No application code or database records were changed by the assistant during this diagnosis.

## Completed small task: clarify the coordinate-action label

Implemented website label: **Apply cached coordinates to people**.

Replaced "Update County and Country fields of FTMPerson table" and changed its completion message to "Applied cached coordinates to people" in MayflowerMewsings `src/pages/controlpanel/GedOperations.jsx`. This describes the existing behaviour without promising that it updates only missing values or only the selected import. Separate steps for adding places and geocoding the place cache remain.

**Validation:** JSX parsing and `git diff --check` passed. The website diff contains only the label and completion-message replacements. Live UI appearance has not been checked; refresh the control panel to see the label. No coordinate update was run for validation.

## Completed small task: reject unknown place matches

At the user's request, removed the binary-search insertion-position fallback from `Mayflower.Core/Domain/Caching/PlaceLookupCache.cs`. Search now returns a cached entry only when the formatted place matches; an unknown or blank formatted place returns null. The existing formatter is retained, so supported formatting differences such as commas versus slashes still work.

Updated `Mayflower.Tests/Places/PlaceLibCoordCacheTests.cs`: replaced the old expectation that `Irnha` should match Irnham, and added coverage for exact/formatted matches and coordinates, absent places before/between/after cached entries, partial names, empty caches and blank places (including a cache containing a blank entry).

**Validation:** regression tests reproduced incorrect matches before the fix. After the fix, all 19 selected lookup, place-library and formatter tests passed. The running API locked its normal build output; tests passed using a separate temporary output directory. `git diff --check` passed. No geocoding service or database update was invoked. Restart/rebuild the API to load the fix into the running application.

This completes the lookup fix. Update scoping and supplied-coordinate preservation were completed next, as described below. Listing unresolved places remains separate work.

## Completed small task: scope coordinate updates to the selected import

At the user's request, restricted the apply-coordinates operation through the whole path:

- Resolve exactly one selected import belonging to the signed-in user. Missing or ambiguous own selections return an invalid-request result before lookup or writing; unauthenticated users are rejected.
- Capture user/import once so a selection change during processing cannot redirect the write or completion status.
- Filter person selection and the final parameterized SQL update by both ImportId and UserId.
- Use the database row Id for updates, rather than CSV/GED-local PersonId, which legacy records can reuse.
- Replace the shared `dbo.__TempLocationUpdate` staging table in this path with a connection-local temporary table. Concurrent operations cannot mix staging rows, and no database migration is needed. Other legacy import-selection methods are unchanged.

**Validation:** 26 selected unit/regression tests passed, including own-user selection, absent/ambiguous selection, changes in selection during processing, database ID selection and ownership of completion status. One SQL Server LocalDB integration test also passed: it deliberately supplied IDs from other imports/users, verified all coordinate fields were unchanged outside scope, and ran two differently scoped updates concurrently. The SQL test uses a new disposable database and no application credentials; the database was dropped after the test. LocalDB required execution outside the sandbox after its runtime could not start inside it. Build output was isolated from the running API. `git diff --check` passed.

Tests are in `Mayflower.Tests/UpdatePersonLocationsTests.cs` and `Mayflower.Tests/CoordinateUpdateSqlTests.cs`. Opt into the latter with `MSGAPI_TEST_COORDINATES_LOCALDB=1`. Restart/rebuild MSGAPI to load the changes into the running application. No genealogy database records were updated by the assistant.

## Completed small task: preserve supplied coordinates

Confirmed requirement: supplied CSV coordinates must skip the entire enrichment path. Do not add that person's place to the cache for coordinate lookup, geocode it on that person's behalf, look up replacement coordinates or write replacement values. Only people who need coordinates should incur that work. Keep original source place text intact.

Further inspection establishes that the CSV path already implements the cache-admission part: `PersonCsvReader` sets `LocationsCached=true` when both CSV fields are supplied, and `MakePlaceRecordCache` excludes such rows. This also distinguishes explicitly supplied zero coordinates from blank fields. Verify this behaviour with regression coverage rather than adding duplicate cache-admission logic. A shared place can still be needed by a different person whose coordinates are missing.

Implemented at the user's request:

- Cache admission and update candidate queries exclude known coordinates, including legacy coordinates with an unset flag. Blank place names are skipped. Primary and alternate locations are handled independently.
- An all-complete import returns before loading the place cache or writing coordinates. Cache admission also returns early, and the place-library dependency is constructed lazily only when a new place actually needs lookup. Existing cached places do not trigger library construction or empty insert calls.
- Only missing pairs with a matching, complete, valid cached coordinate pair are staged. Unmatched places and invalid/incomplete cache entries do not generate coordinate writes.
- SQL checks both the requested pair and its current missing status at write time, so already-filled pairs are protected even if a row changed after selection. Existing user/import scoping and isolated staging remain in effect.
- A successfully filled primary pair sets `LocationsCached=true`, avoiding repeated enrichment and preserving valid zero values. Explicit CSV zero values already carry that flag. Alternate missingness uses the existing zero-pair representation; there is no separate alternate provenance flag in the current schema, and CSV imports do not supply alternate coordinates.

**Validation:** 66 selected unit/regression tests passed, covering CSV parsing, admission, all-complete early exits, deferred library construction, exact place lookup, scope and independent coordinate-pair handling. The updated disposable LocalDB integration test also passed: explicit CSV zero values and legacy supplied pairs remained unchanged, only missing pairs were filled, repeated writes preserved previous results, and concurrent user/import scopes stayed isolated. `git diff --check` passed. No genealogy database records were updated, and no migration is needed. Restart/rebuild MSGAPI to load the fix.

New regression tests are in `Mayflower.Tests/CoordinatePreservationTests.cs`; SQL coverage is in `Mayflower.Tests/CoordinateUpdateSqlTests.cs`.

## Deferred task: report unresolved places

Provide a count/list of places that still need coordinates after the manual flow, scoped to the user's selected import. Retain the source place text for review and avoid implying that an import is fully located merely because processing finished.

**Finish:** the user can identify the affected people and original place strings, while resolved/supplied coordinates remain untouched. Decide where this list should appear before implementation.

## Current priority: make person data available to ChatGPT

The user has moved this ahead of unresolved-place reporting. The goal is for ChatGPT to mine FTMPersonView for genealogical leads, including producing candidate duplicate lists. The requested product flow is an **Export to Drive** button in MayflowerMewsings, sending the dataset to their separate Google Drive account already linked to ChatGPT. A manual upload from this conversation is not the intended finished feature.

Reported size: approximately **7,000 people now**, growing to **40,000–50,000** after further imports. Design the export for at least that volume, measure actual bytes as well as row count, and verify complete-data access from ChatGPT. Row count alone does not establish file size or analysis limits.

The Drive connector profile was checked and returned **George_Genealogy**, `georgegenealogy6@gmail.com`. All-own-import scope and new dated copies are confirmed. The implementation uses the app-created **MayflowerMewsings Exports** folder and raw CSV with a JSON field guide. Local connection, upload and complete readback through ChatGPT's Drive connector are now verified.

Confirmed on 1 December 2026: the user signs into MayflowerMewsings with a **different Google account**. The genealogy account is entirely separate. Keep the website login and export destination as independent connections: source-data access is determined by the signed-in website user, and the genealogy account supplies authorization for the destination Drive. Connecting the export destination must not sign the user out or replace their website identity.

Google Cloud setup progress: the existing website sign-in client was found in project **Georges Trees** (`georges-trees`), under **GeorgesTrees**. Google Drive API is enabled; the app is **Testing / External** and the genealogy account is a test user. The separate **MayflowerMewsings Drive Export** web client's credentials and public settings are in local API user secrets. SSMS confirmed **UserId 1 owns all 7,279 records**; both supplied website accounts are mapped privately to that owner. The local API was rebuilt/restarted, its export config reports ready, and the connection endpoint requires authentication (401 without a token). Genealogy-account consent and the first real export/readback succeeded. Publishing/long-term token lifetime remains a later setup concern; preserve existing sign-in URLs during testing.

**Live verification, 1 December 2026:** the user connected the separate genealogy account and clicked Export to Drive. The website reported **7,279 people**, completed at **21:57:02 Europe/London**. ChatGPT's Drive connector listed both files in [MayflowerMewsings Exports](https://drive.google.com/drive/folders/11nmN_ttRdQFcYE3yLgTwd-HsAzXOuLga), downloaded the complete [CSV snapshot](https://drive.google.com/file/d/18_MUmg27vQtYheVEntaEAWSA8pRS52QD/view), and retrieved its [JSON field guide](https://drive.google.com/file/d/1ealMAdbAabclXRAYUpIgstG_8dgLutJV/view). Parsing the downloaded CSV found **7,279 rows, 29 columns, 7,279 distinct database IDs and 1,759,345 bytes**. The columns, row count and byte count match the metadata. Every row has UserId 1; ImportId 2 contributes 20 rows and ImportId 4 contributes 7,259 rows. This verifies full-data access here, beyond a search snippet or website success message. A candidate duplicate report, a second dated export, later token refresh and production hosting have not yet been exercised live.

Two website sign-in addresses are configured privately against verified data owner **UserId 1**. Each website identity connects its export Drive separately.

Confirmed export scope: **all imports belonging to the signed-in website user**, regardless of which import is currently selected. Include every subtree and retain ImportId/Origin and database IDs so findings remain traceable across imports. Do not include other website users' records.

Confirmed repeat-export behaviour: **create a new dated copy on every export**. Preserve earlier snapshots and return the link to the newly created file. Use a timestamped name such as `FTMPersonView_2026-12-01_14-30-00.csv`, with a unique suffix if required to distinguish exports in the same second. Display export timestamps in Europe/London time and include an unambiguous UTC timestamp in metadata.

### Existing code inspected

- `Mayflower.Core/Data/Repositories/Helpers/FTMPersonViewCsv.cs` already serializes people to CSV, but its `ToCsv` method filters out Smith/Jones surnames, missing birth years, names containing "unknown", Origins containing "pat" and other rows. Its exported columns omit ImportId and parent IDs. It cannot be reused unchanged as a complete analysis export.
- The API exposes existing person/duplicate searches through `Mayflower.API/Schema/SubQueries/DNAQuery.cs`. These are application queries, not an established ChatGPT connection; review their filtering and ownership before reuse.
- A duplicate-generation handler exists at `CreateDuplicateList/CreateDupeEntrys.cs`. It currently calls `GetComparisonPersons(0)` and deletes duplicate entries globally. Treat it as existing matching logic to inspect, not a scoped read-only tool to expose as-is.
- At initial inspection no Drive/Sheets export implementation existed. The new implementation now lives in `Mayflower.API/DriveExports`, `Mayflower.API/Controllers/DriveExportController.cs`, and website `src/pages/controlpanel/DriveExports.jsx`.
- Website `src/shared/GoogleIDS/GoogleIDX.jsx` uses `google.accounts.id` and receives an ID-token credential for site sign-in. `Mayflower.API/GoogleTokenValidator.cs` validates that credential. No Drive OAuth access-token flow was found. Drive upload authorization must be added separately; the Drive connection in ChatGPT does not supply website credentials.
- The website's GraphQL client sends its bearer token, but `src/pages/controlpanel/apiService.jsx` currently does not attach that header to its REST requests. New connection/export/status requests must send authenticated site requests and use a verified mapping from the authenticated identity to the application's data owner. Do not trust a UserId supplied by the browser.
- No reusable export-job worker or protected Drive-token storage was found in the inspected API/core source. Existing `Task.Run` handlers are not a persistent export-job system.

### Proposed website workflow

1. Add **Export to Drive** to the MayflowerMewsings control panel. Show the connected export-account name, latest successful export time, row count and a link to the exported data.
2. Provide a separate **Connect export Drive** action. Let the user select and authorize the genealogy account, then display the verified destination account beside **Export to Drive**. Keep its authorization separate from the existing website sign-in. Refresh credentials are protected server-side using persisted Data Protection keys and private local state.
3. The button requests a complete, authenticated MSGAPI export of **all imports owned by the current user**, as confirmed. The selected-import setting does not restrict the export. Include IDs, parent links and provenance without the old helper's analysis-specific row exclusions.
4. Create a UTF-8 CSV snapshot and a field guide/metadata file in a chosen Drive folder. A raw CSV is the initial recommendation; native Google Sheets is an alternative if desired after validating the actual dataset and retrieval workflow. Stream database rows and use Drive upload appropriate to the actual file size; do not require all records in a JSON payload rendered by the browser.
5. Create a **new dated snapshot on each export**, as confirmed; do not replace earlier exports. Only report success after upload completion, with rows, export time and the new file's link. A failed run must not be displayed as a fresh export. The UI may remember the latest successful export link while keeping all previous copies intact.
6. In ChatGPT, retrieve the result through the existing genealogy Drive connection, verify schema and complete row count, then demonstrate a candidate duplicate report with source IDs and reasons. Exporting the file does not itself start ChatGPT analysis or make a live SQL connection.

The website feature needs its own Google Drive authorization. Google's [identity overview](https://developers.google.com/identity/gsi/web/guides/overview) distinguishes site-sign-in ID tokens from API access tokens; [Drive scopes](https://developers.google.com/workspace/drive/api/guides/api-specific-auth) describes the limited `drive.file` permission for app-created/selected files, and [Drive uploads](https://developers.google.com/workspace/drive/api/guides/manage-uploads) supports creating/updating file contents. Prefer access limited to export files; credentials and tokens must not be logged or committed.

### Implemented architecture

The browser starts and monitors the export. MSGAPI owns database reads, snapshot generation and Drive upload. No ChatGPT API integration is needed to create these exports; analysis uses the user's existing ChatGPT-to-Drive connection afterward. Setup instructions are in [DriveExportSetup.md](DriveExportSetup.md).

**Separate Drive connection:** use Google's server-side authorization-code flow. Start the flow from an authenticated website request, let the user choose the genealogy Google account, and bind the callback to the initiating website user using expiring, single-use state. Exchange the code in MSGAPI and store the refresh credential encrypted server-side. Request only the identity information needed to show/verify the destination and limited `drive.file` access. Tokens, the OAuth client secret and resumable upload session URLs must not be returned in normal status responses or written to logs. Refresh/reconnect and disconnect behaviour belong to this connection service. The existing website sign-in remains separate.

Google Cloud setup is required: enable Drive API and configure a web OAuth client, consent settings/test-user access as applicable, and the exact local/production callback URLs. Inspect the existing project's OAuth configuration before deciding whether to reuse its client. Configure secrets through the environment/secret store rather than Git. Follow the [server-side OAuth guide](https://developers.google.com/identity/protocols/oauth2/web-server) for token exchange, state validation and refresh behaviour.

**Complete snapshot generator:** add a dedicated analysis export path rather than changing the old helper's filtering silently. Query all FTMPersonView rows owned by the verified website user, in deterministic Id order, across all imports. Include parent IDs, complete year ranges and source/import metadata, preserving original text. Write properly escaped UTF-8 CSV incrementally to a job-specific temporary file, counting rows and bytes actually serialized. Keep snapshot consistency and concurrent imports explicit; select a database-supported consistent-read method during implementation, and derive metadata from the produced snapshot. Do not hold a database transaction open during the Drive upload. Remove the temporary file after completion/failure.

**Drive export job:** the implementation persists export/connection/state records in a private local SQLite database, separate from genealogy data. It records export ID, source user, captured destination connection/folder, timestamps, state, row count, byte count, Drive links and bounded errors. A single background worker handles queued/preparing/uploading/completed/failed states and restart recovery; a process lock prevents multiple workers sharing this state directory. User identity and destination are captured when queued, and both the requested connection version and source owner are checked. Repeat clicks are disabled; retrying the same submission identifier is idempotent. No genealogy-database migration is needed. Multi-instance hosting requires a later shared-store design; this implementation requires persistent private storage and one API instance per data directory.

Create a new timestamped CSV file for each requested export in the chosen folder. Use a resumable Drive upload for larger exports and interrupted-transfer recovery. Google's [upload guide](https://developers.google.com/workspace/drive/api/guides/manage-uploads) recommends resumable uploads above 5 MB. Keep the upload associated with its export ID so an interrupted response/retry can be reconciled without creating another copy. Verify the completed file's ID, destination folder and byte size before marking the export successful. Preserve all earlier snapshots.

**Proposed endpoints** (names may be adjusted to repository conventions):

| Endpoint | Purpose |
| --- | --- |
| `POST /exports/drive/connection/start` | Begin Drive consent for the authenticated website user; return the authorization URL. |
| `GET /exports/drive/connection/callback` | Validate single-use state, exchange the Google code and complete the connection. This callback uses the saved initiating identity rather than expecting a site bearer token from Google's redirect. |
| `GET /exports/drive/connection` | Return destination account/folder and connection state, with no credentials. |
| `DELETE /exports/drive/connection` | Disconnect the export destination without changing website sign-in. |
| `POST /exports/drive` | Queue a dated export of all own imports; return its ID/status URL. |
| `GET /exports/drive/{exportId}` | Return only the requesting user's export progress/result. |

**Control panel:** a compact exports section shows `Connect export Drive`, the verified destination account, folder, `Export to Drive`, current state and the last successful result. While exporting, disable repeat clicks. On completion, show e.g. `Exported 7,000 people`, the snapshot date and `Open in Drive`. Connection expiry and upload errors should give a usable reconnect/retry action. Keep data generation out of the browser.

**Build in four reviewable steps:**

1. **Complete analysis export.** A scoped snapshot generator with exact row counts, full required columns and no hidden surname/date exclusions. Test escaping, parents/provenance, ownership and a 50,000-row fixture. This is the first small implementation task, and can be verified before Drive credentials are configured.
2. **Connect the separate genealogy Drive.** Add connection persistence, OAuth callback and status/disconnect, then verify the displayed destination is the genealogy account while website sign-in remains unchanged.
3. **Upload a dated snapshot.** Add export job tracking and resumable upload. Verify a completed file's metadata/readback, distinct snapshots across runs, ownership, token refresh and failure/retry handling without touching older exports.
4. **Wire the button and prove ChatGPT access.** Exercise the user workflow, then read an actual export through the genealogy Drive connection, verify the complete row count and generate a candidate duplicate report with record IDs and reasons.

Implemented defaults: raw UTF-8 CSV plus a JSON field guide/metadata companion, stored under an app-created `MayflowerMewsings Exports` folder in the genealogy Drive. `FolderName` is configurable before first connection. The folder is reused by app metadata; selecting arbitrary existing folders is not included in this first version.

### Implementation and verification status

- Website controls are present for connecting/reconnecting the separate Drive, exporting, refreshing connection state, disconnecting and viewing results. They send authenticated website requests and bind export submissions to the displayed destination connection.
- The backend enforces the configured website audience and verified owner mapping, validates one-time OAuth state and PKCE, requires the configured genealogy destination email, encrypts saved refresh/upload-session credentials, and uses resumable upload with completed-file metadata verification.
- Snapshot generation includes all owned imports with no old helper's surname/date filters. It streams all 29 selected columns, retains original values and parent/provenance IDs, and counts the actual serialized rows/bytes.
- **91 selected .NET unit/regression tests passed**, including a 50,000-row generation test, separate account connection, state replay/expiry, private/idempotent jobs, destination changes, restart recovery and simulated resumable uploads. **Two disposable LocalDB integration tests passed**, including the actual SQL snapshot source across owned imports. Existing coordinate safeguards were also rechecked.
- Website behaviour checks passed for setup state, account display, bearer headers, destination binding, progress, completed links and retry idempotency. JSX parsing and both repositories' diff checks passed. Desktop and 375-pixel component previews were inspected; no horizontal overflow was detected. These are component checks, not a claim of live OAuth completion.
- **Live verified:** local Google setup and owner mapping, separate-account consent, a website-driven upload and complete ChatGPT readback of all 7,279 rows and 29 columns. The user initiated the upload; ChatGPT independently read and checked the Drive files. No genealogy records were changed by this verification. The first candidate duplicate report is next; production hosting and longer-term OAuth behaviour remain follow-ups.

### Proposed data contract

Use the verified read-only snapshot on the connected genealogy Drive for one useful analysis before automating refresh or adding database writes. The artifact is a complete CSV export with stable record IDs, accompanied by a field guide describing columns, missing-value conventions, export scope, timestamp and row count. The first real snapshot is 1,759,345 bytes for 7,279 rows; measure later larger exports before deciding whether file boundaries or native Google Sheets conversion are needed. Export all imports belonging to the signed-in user, without the old CSV helper's hidden surname/date filters. The database remains authoritative; candidate duplicate findings are separate review output, not automatic merges.

| Access route | Role / tradeoff |
| --- | --- |
| CSV snapshot made available in a chat | Smallest proof of analysis; refresh explicitly when source data changes. Measure actual file size before choosing file boundaries. |
| Snapshot or native Sheet in connected Google Drive | Persistent destination consistent with the original plan. Confirm the connected account and that the complete data can be retrieved for analysis; text-search snippets alone do not prove all rows were examined. |
| Custom ChatGPT tools backed by MSGAPI | Potential later route for fresh, filtered records, person/family retrieval and candidate generation. Requires an appropriate ChatGPT connection, authentication and scoped backend tools; an HTTP endpoint by itself does not establish ChatGPT access. Useful if scale or repeated refresh makes snapshots awkward. |

Minimum analysis fields: database Id, PersonId, ImportId, Origin/subtree, names, YearStart/YearEnd, Location and alternate place details, coordinates, FatherId, MotherId and relevant flags. Retain source metadata useful for evaluating leads, and include export timestamp, scope and row count. Parent IDs and import/subtree provenance help distinguish repeated people across trees from conflicting records. Data volume, rather than assuming the whole table fits one Sheet or file, determines the initial format.

For duplicate analysis, use a documented calculation over the loaded rows to generate candidates, then explain matches and conflicts. Do not equate shared names with proven identity. Each result should include both database IDs, import/subtree provenance, supporting evidence and conflicting or missing information.

**Completed live milestone:** connect the genealogy account from the website, export the actual data and verify complete ChatGPT readback. All 7,279 rows are readable, with matching schema and row/byte counts.

**Completed small task:** the user replaced the sample's illustrative IDs with real matching person-row IDs. ChatGPT retrieved and parsed the revised CSV and verified both records in the exported snapshot. Both rows belong to one sample group and refer to different trees. No duplicate list was replaced.

**Preview implemented:** `POST /exports/drive/duplicates/preview` accepts a Drive file ID and the displayed connection ID. It uses the verified website-to-UserId mapping, saved separate Drive connection, a bounded CSV download and a parameterized read of current owned person records. It returns grouped person details, counts and the existing maximum-YearStart representative year. Both sample and complete reports can be previewed. Preview never writes DupeEntries; complete previews also read the existing list and issue a protected replacement token. Live service readback and the signed website sample preview are verified below.

**App-created file and live service verification completed:** `POST /exports/drive/duplicates/sample` creates a new dated, header-only CSV through the existing limited Drive grant, bound to the current website owner/connection and a request ID. The user chose this workflow rather than a Google file picker. MSGAPI created [the app-owned sample CSV](https://drive.google.com/file/d/1LAgwCt4ogxhyE31fJrC9plMayyrCyp8_/view?usp=drivesdk); ChatGPT updated that same file ID with the user's verified 82-byte sample. A live invocation of the preview service using the saved connection and current genealogy database returned `readOnly=true`, ReportType=`sample`, two people (**80998, 80999**) and one group (**test-match-1**) across the expected two trees. This establishes app access after another app updates the file's contents. The original manually uploaded sample remains unchanged. No DupeEntries rows were inserted or deleted.

The local API was rebuilt/restarted; build passed with zero warnings/errors, public configuration is ready and unsigned preview requests return 401. MayflowerMewsings now has **Create sample CSV** and **Preview duplicate CSV** controls in the connected account's exports section. Live service readback and signed interaction through the website are verified.

**Website preview completed, 2 December 2026:** after resolving the build lock and the duplicate API launch, the user supplied a screenshot of the control panel previewing the app-created CSV. It shows **one match group**, **two person records**, GroupId **test-match-1**, and IDs **80998 and 80999** in the expected two trees. This completes the read-only slice through the actual website, MSGAPI, connected Drive and current database. The next phase is importing a validated complete report to replace only the authenticated data owner's DupeEntries in one transaction; samples remain preview-only.

**Build issue resolved, 2 December 2026:** the background API launched from the normal build directory was locking Mayflower.Core.dll and causing MSB3021 on subsequent IDE/API builds. It was moved to a separate temporary runtime directory, retaining the development launch profile and content root. The normal solution build now succeeds with zero warnings/errors while the API is running; the website production build also succeeds. API configuration and the control panel both return HTTP 200. No application-code change was needed for this file-lock issue; the isolated startup commands are documented in `DriveExportSetup.md`.

**IDE launch conflict resolved:** the user then tried to launch another API on port 5001 while the isolated background instance was still running. The assistant stopped only its verified background process and confirmed no listeners remained on port 5001. Leave the API stopped for the user's IDE launch; do not start a second background copy. Use one launch mode at a time.

**Validation:** 39 focused tests passed across sample creation, duplicate preview, Drive export/upload and route authentication. Coverage includes CSV quoting/BOM/invalid data and sample-only reports, row/byte limits, person ownership, connection changes, group membership and repeated tree combinations, fixed Google download URLs and Drive file/folder access. One disposable LocalDB integration test passed, including the preview SQL reader's use of database Id and UserId filtering. Both website behaviour scripts passed, covering authenticated export requests, sample creation/retry identity, Drive-link parsing, connection binding, grouped results, stale-preview clearing and invalid links. Desktop and 375-pixel component previews were inspected; the mobile table scrolls within the page, with no page overflow. The browser component checks use simulated API responses; actual Drive/database readback was checked separately through the preview service.

**Following matching pilot:** produce a read-only report of up to ten tree combinations from the exported snapshot, with the most recent plausible representative person-match group for each combination. Finished means each reported group has database row IDs, ImportId/Origin, matching evidence, conflicts and missing information, plus a clear explanation of the comparison and representative-selection rules. Compare it with the existing generator on the same bounded data, including known matches and non-matches. If no candidates meet those rules, report that result. This pilot validates the matching approach and result format; it is not a complete replacement list. Do not merge records or import suggestions yet.

### Proposed next feature: return duplicate suggestions through Drive

**Latest source inspection, 2 December 2026:** the newest Drive export is [39,659-row FTMPersonView snapshot](https://drive.google.com/file/d/1ZX9gkhTXRltgT2DATHE8BbLxdj3RWHk4/view?usp=drivesdk), with its [metadata](https://drive.google.com/file/d/1mcTZY5PvgL7hEg1yqoO5sFAjSRhVq3u5/view?usp=drivesdk). All 9,913,384 bytes were downloaded and matched the metadata; all 39,659 rows were parsed and database IDs are unique. Imports 2, 4 and 5 contain 20, 7,259 and 32,380 rows. There are 455 named Origins plus 761 blank-Origin records. All 47,887 nonzero parent references resolve uniquely using ImportId/PersonId, and none crosses an Origin boundary. SubTreeName and RootPerson are empty/unset throughout; most rows have Lineage markers such as mat, matp and pat. Source/SubGroup/SegInfo are largely unpopulated.

Original-source inspection confirmed that imports 4 and 5 contain **1,240 and 349 repeated original person-ID groups**, respectively, whose names, birth years, places and parent IDs agree exactly. Every original row maps to the stored export in import order with zero discrepancies in name, Origin, birth year and location. Original IDs are scoped to their source import; equal numeric IDs in different source files are never treated as identity evidence. This supports the user's observation that shared ancestors are already present as separate occurrences and can be matched with the existing results format.

The importer also drops four cross-Origin parent references in import 5 because it resolves parents within the same Origin and uses zero for a missing in-Origin target. These are a separate data-integrity issue: child row IDs 85464 (mother), 85465 (father), 87985 (mother) and 112507 (father). No live parent links are repaired in this task, and no new single-row/multiple-tree result format is implemented. The user clarified that ordinary repeated ancestor occurrences are sufficient for the current duplicate-report task.

**Complete candidate run delivered, 2 December 2026:** updated the existing [app-owned results CSV](https://drive.google.com/file/d/1LAgwCt4ogxhyE31fJrC9plMayyrCyp8_/view?usp=drivesdk) in place and renamed it `DuplicateSuggestions_2026-12-02.csv`; its ID and export folder are unchanged. All 39,659 source rows were inspected. Excluded 761 records without a named Origin and 1,884 named-Origin records with missing/placeholder names; 37,014 rows were eligible for identity matching. The report is the full run under the conservative rules below, rather than a bounded sample. It contains potential matches, not proof that identities are identical or that every possible duplicate has been discovered.

- Strong evidence: repeated original person ID within one verified source import, with identical name/year/place/parent-ID details. Equal IDs across different imports are never identity evidence.
- Other matches require compatible names and known birth years within three years, corroborated by a specific place, identified parent or independently matching child. Unknown birth years require both identified parents. Name and surname variants require parent support. Clear parent contradictions are rejected. Broad county/country equality alone is insufficient.
- Every pair in a larger identity group needs supporting evidence. A chain of matches is not collapsed into a single identity. Keep one record per named Origin and one representative group per exact Origin combination. Select the greatest member YearStart; ties use source-ID/family evidence and stable row-ID ordering. Do not invent dates.
- The run found 2,524 qualifying identity pairs and 2,082 maximal groups before representative selection. The final **145 groups** contain **322 entries / 318 distinct stored people**, spanning **160 Origins**. Group sizes: 120 pairs, 19 triples, five groups of four and one group of five. Fifteen selected groups include supported name variants. All selected members have known birth years.

**Live validation:** the 8,850-byte CSV has SHA-256 `1a964fa37d940c3d0b6c692b9467ec714648d112a0c52ad913bb80e06c198870`. After upload, MSGAPI downloaded the file through its existing saved connection and returned the same checksum, ReportType=`complete`, 145 groups and 322 entries. Names, dates, locations, ImportId and Origin of every preview member match the source snapshot. The complete-report preview returned an available replacement action and **2 existing database entries**; the assistant never invoked Import/Replace. The source snapshot, report, evidence, matching script, previous sample and sanitized readback are archived privately under ignored `Mayflower.API/App_Data/DriveExports/duplicate-analysis/2026-12-02/`.

**Next small task / clear finish:** on the control panel, preview the same results-file ID again. Confirm the 145-group / 322-entry totals and review representative examples, especially spelling/date variants. The user can then select **Replace duplicate list** if satisfied; merely updating or previewing the CSV has not changed DupeEntries. Four lost parent links remain a separate backlog item.

The user wants candidate matches to appear in the existing **DNA.DupeEntries** table and MayflowerMewsings duplicate finder. The route is ChatGPT producing a result file in the genealogy Drive, followed by the website asking MSGAPI to import it. Read-only preview and the complete-list replacement API/UI are implemented; the genuine complete candidate report is now populated and live-validated. User review and the live replacement remain. No live duplicate records have been inserted or deleted by the assistant in this task.

**Confirmed requirement:** preserve **one representative match per distinct combination of trees**, choosing the match **closest to the present time in those matching trees**. A representative match is a group of corresponding person records, with one member per tree, stored as rows sharing an Ident. For example, if trees A and B have plausible shared-ancestor matches dated 1720, 1790 and 1850, publish the 1850 match for A+B. Do not publish every matching ancestor for that same tree combination. Internal analysis may retain the other candidates and evidence to support selection. Recency applies after establishing that a match is plausible; better supporting evidence alone does not justify choosing an older representative over an otherwise valid newer match.

**Confirmed results format:** CSV. The user created the first sample manually as `duplicate-suggestions-test.csv` in MayflowerMewsings Exports. After the per-file access test, they explicitly chose an MSGAPI-created results file that they or ChatGPT can fill; that second, app-owned sample is now created and populated as described above. Minimal first-sample structure:

```csv
ReportType,GroupId,PersonRowId
sample,test-match-1,101
sample,test-match-1,202
```

The numbers 101 and 202 are illustrative placeholders, not verified matches. The verified sample now uses 80998 and 80999. A shared GroupId connects the member rows; ReportType=sample prevents replacement. Names, dates, Origin and ImportId are resolved from database rows. CSV v1 keeps these three columns; complete reports use ReportType=complete on every row. Their declared coverage is not independently proven by the importer. Keep source-export provenance and match evidence alongside the file; the file ID/content hash and protected preview bind the actual import. The full contract, including explicit no-matches reports, is documented in `DriveExportSetup.md` section 7.

**Complete-list replacement implemented at the user's request:** the website now creates generic app-owned results CSVs, previews sample or complete reports, displays old/new entry counts and enables **Replace duplicate list** only for complete reports with a valid preview token. The API binds the preview to the website subject, UserId, connection, file bytes, referenced people, current duplicate list and a 15-minute expiry. SQL rechecks those people/list under a serializable transaction and table lock, allocates the existing schema's IDs safely, deletes only the authenticated owner's old rows and bulk-inserts the replacement with constraints/triggers enabled. It verifies stored values before commit. A failed insert, changed data/connection or altered stored values rolls back the whole replacement. A repeated approved report recognizes an already matching list instead of accumulating rows. No schema migration was needed.

**Replacement validation:** 50 focused .NET tests and three disposable LocalDB integration tests passed. SQL cases include 3,000 rows/1,500 groups, ownership boundaries, database row Id versus imported PersonId, retry, concurrent owners, rollback after insert/connection failures, changed people/lists, trigger-altered values and explicit empty replacement. Both UI behaviour scripts passed, including sample blocking, complete-report counts, token-bound retry, stale-preview clearing and the stats-refresh callback. The full solution build passed with zero warnings/errors in an isolated output directory; the website production build passed. Desktop and 375-pixel previews were inspected. The user's IDE/API process and live DupeEntries were left untouched; restart through the IDE to load the implementation.

**Initial sample readback, 2 December 2026:** the user uploaded [duplicate-suggestions-test.csv](https://drive.google.com/file/d/1SHTPLLgdGzm0uTZHpYgYOtEwDcXPuwfy/view) into MayflowerMewsings Exports. ChatGPT retrieved the original 80-byte CSV and parsed the expected three columns and two rows, both marked `sample` and sharing `test-match-1`. That first version still contained illustrative IDs **101 and 202**, neither present in the verified 1 December snapshot.

Read-only source inspection identified a suitable candidate test pair: **80998 and 80999**, in Origins **George William Thackray** and **Kathleen M Harmston**, respectively (both ImportId 4, UserId 1). Their names, year ranges and source location agree; the corresponding father records agree on name/year, as do the mother records. Both parent pairs are present in the snapshot. This is a supported test candidate, not an automatic merge decision.

**Revised sample verified, 2 December 2026:** the user updated the same Drive file, modified at **10:24:00 UTC**. ChatGPT fetched the current 82-byte CSV and parsed IDs **80998 and 80999**, both with ReportType=`sample` and GroupId=`test-match-1`. Both IDs exist in the exported snapshot and belong to the two Origins above; neither is missing. The assistant updated no Drive file or database records. Live database freshness and MSGAPI's Drive read access remain to be checked by the reader/preview slice.

Code inspection on 1 December 2026 establishes:

- `CreateDupeEntrys.Execute` calls `DeleteDupes()` and `GetComparisonPersons(0)`. The SQL delete clears the entire DupeEntries table, and the comparison selection does not filter by UserId. A new import path must not reuse this unscoped replacement behaviour.
- `PersonIdentifier.Equals` rejects people with the same Origin and opposing maternal/paternal Origin markers. It compares normalized name keys, dates when available and coordinates/county when available. It does not compare parents or broader family context. The outer loop scans the comparison list for each person, giving quadratic candidate-comparison growth.
- `Group.Add` permits only one member per Origin. The generator then groups matches by the combination of included trees and retains the group with the latest year. It therefore does not publish every plausible person match; the current result acts as a representative connection between sets of trees.
- The duplicate finder groups stored rows by `Ident`. The table holds one person row per group member. Despite its name, `DupeEntries.PersonId` is populated with **FTMPersonView.Id**, not the source person identifier. Preserve this distinction when importing results.
- `MatchType` currently represents paternal/maternal classification (1/2, otherwise 0); it is not a confidence score. The table has no dedicated explanation, confidence, report ID or source-snapshot field. Preserve reasoning in the report initially and decide whether companion storage is needed before implementing durable import/review history.

Recommended direction, subject to the remaining decisions:

1. Keep the dated source export. Perform reproducible candidate generation over the actual rows; use ChatGPT to help develop matching rules and assess ambiguous names, places and family context. Candidate discovery should be broad enough to catch variants missed by the current name-key rules. Measure match quality and runtime against a small reviewed reference set before assuming an AI-led approach is faster or more accurate. See [OpenAI evaluation guidance](https://developers.openai.com/api/docs/guides/evaluation-best-practices).
2. Write the agreed v1 **CSV** result file in Drive, using one row per member person and a common GroupId for each representative match. ReportType declares sample or complete coverage; file ID/content hash identify the imported version. Keep the source-export reference, matching rules, evidence, conflicts and reason for choosing each representative alongside the CSV. The initial importer consumes the three-column membership format; richer embedded metadata can follow later. Treat model confidence as a review aid, not a measured probability. Do not invent person records or collapse weak pairwise links into a confirmed identity group.
3. Add a website action such as **Import duplicate suggestions**. MSGAPI reads the selected report and validates its format, source snapshot, member existence and ownership, repeated report imports and changes since export. It obtains names, places, dates, ImportId and UserId from current authorized database rows, rather than trusting copies of those fields in the report.
4. Preview the import outcome, then replace the authenticated data owner's existing DupeEntries with the validated complete report, preserving compatible Ident/membership semantics and unrelated users' results. Delete and insert within one transaction so a failure leaves the previous list intact. Existing duplicate pages can display the rows; displaying explanations or review status would be separate UI work. No person records are merged by importing suggestions.

**Live Drive access check, 2 December 2026:** a read-only probe used the existing saved MSGAPI connection and its Data Protection keys, without printing credentials. Google returned **200** for the app-created people export and **404** for the manually uploaded sample, which the ChatGPT connector can independently read. This confirmed a per-file access gap rather than an absent sample. MSGAPI requests `drive.file`; being in the same account or folder does not establish access to another app's file. The preview API reports an actionable 403 for an inaccessible sample. The user selected **app-created results files**, and the subsequent create/update/read round trip succeeded. No broader scopes, browser API key or Google Picker setup were needed. See [Google Drive file scopes](https://developers.google.com/workspace/drive/api/guides/api-specific-auth).

**Confirmed representative-selection direction:** choose the valid shared-person match closest to the present, retaining the existing recency approach. The current rule selects the candidate group with the greatest `LatestTree`, which is the maximum member birth-year start (`YearStart`, via `BirthYearFrom` and `Item.YearFrom`), not the newest import. Thus it favours the group containing the most recently born person. Equal values retain the first encountered group; no explicit stable tie-break is defined. Missing or conflicting dates must remain visible in the report; do not invent a year to rank a candidate. Any refinement for tied or uncertain dates can be decided using actual examples.

**Confirmed import behaviour:** a new complete report **replaces** the user's previous duplicate list; do not append suggestions. Validate the full report before changing DupeEntries, then delete and insert atomically within the verified database UserId's scope. Both configured website identities for the same UserId refer to the same replacement scope. Preserve other users' rows and leave the existing list intact if validation or persistence fails. The report must explicitly distinguish a complete result from a partial/pilot result; a bounded pilot report must not be used as a complete replacement. Reimporting the same report must not accumulate rows.

Import scope and new-dated-copy behaviour are confirmed; the initial implementation uses CSV and the app-created folder. A precise source row count can be checked read-only against the configured website data owner:

```sql
SELECT COUNT_BIG(*) AS PersonRows FROM [DNA].[FTMPersonView] WHERE [UserId] = @UserId;
```

Current official references checked: [Data analysis with ChatGPT](https://help.openai.com/en/articles/8437071-data-analysis-with-chatgpt), [file upload limits](https://help.openai.com/en/articles/8555545-uploading-files-and-audio-to-chatgpt), and [custom MCP connections](https://help.openai.com/en/articles/12584461-connecting-custom-mcp-servers-in-chatgpt). Access and limits depend on the ChatGPT surface/account. The genealogy account, target folder and complete snapshot retrieval have been verified through the connected Drive tools; duplicate analysis is the next task.

### Source place quality

The user notes that some malformed place text comes directly from the source CSV. Fixing every source address is not a prerequisite for progress.

Confirmed first-version policy:

- Preserve original place text and coordinates supplied by the CSV.
- Skip cache admission and coordinate enrichment for locations already supplied with coordinates; do not spend lookup/write work replacing known values.
- Use a normalized value for lookup, keeping the source text intact.
- Fill missing coordinates only when the place can be matched reliably. A near alphabetical cache entry is not a valid match.
- Leave unresolved places without inferred coordinates and provide a list for later review. Manual correction tools and more advanced matching can follow if useful.

The user confirmed that leaving unresolvable places without coordinates and listing them for later review is acceptable. Resolving every malformed source address is outside the first-version finish criteria.

## Ordered backlog

| Order | Small deliverable | Clear finish / dependency |
| --- | --- | --- |
| 1 | New CSV imports populate TreeRecord — user checked. | Treat creation as working. Use the optional diagnostic only if a specific discrepancy emerges. |
| 2 | Reconcile CSV documentation with the implementation. | Documentation accurately describes trees, groups, Origin and person/parent ID remapping. Historical data repair is a separate task only if needed. |
| 3 | Coordinate-action wording, exact place matching, update scoping and coordinate preservation completed. | Syntax/diff checks and focused unit/SQL tests passed. Next provide unresolved-place reporting. |
| 4 | Decide and complete SubTreeName retirement. | Confirm whether removal means the DB/model field or also the CSV header; inventory both repositories, choose existing-data reconciliation, update all affected persistence paths and verify import/read behaviour. Requires separate approval to implement under the present planning-only scope. |
| 5 | Clarify tree-group behaviour. | Describe the current user-facing group search/filter purpose; decide whether file groups suffice or whether a new source for original memberships is needed. Do not invent lost memberships or equate SubGroup with them without evidence. |
| 6 | Website Export to Drive and complete ChatGPT readback verified. | Local setup and first real export passed: 7,279 rows, 29 columns, matching row/byte counts. Next produce a small candidate duplicate report with both IDs, provenance and evidence. |
| 7 | Make one historical-record collection accessible. | Inventory one collection, choose folder and descriptions, upload to the intended George genealogy account and demonstrate retrieval of a known record. Expand only after access works. |
| 8 | Audit and define segment storage and API contract. | Establish existing code, a sample segment, IDs, owner, genome build, chromosome, start/end units, cM and provenance; choose whether database or Drive is authoritative. Define read/write validation and round-trip behaviour before coding endpoints. |
| 9 | Deliver one segment read/write slice. | One authenticated user can retrieve, create and edit a segment, persist it, and retrieve the same values after reload. Include relevant ownership and invalid-input checks. Drive sync/export belongs here only if required by the chosen storage model. |
| 10 | Deliver a minimal chromosome painter in MayflowerMewsings. | Read real segments, display chromosome bars and a legend, paint/edit one segment and save/reload it through the API. Decide display conventions first; defer visual polish and advanced comparisons. |

## Decisions to resolve gradually

Ask only the next relevant question, rather than answering this whole list at once:

- Do older imports need tree backfilling? Revisit only if those imports are still needed.
- Should blank subtree names be rejected or given an explicit label?
- What should tree-level CM represent when rows differ or have fractional cM?
- Does field removal include the incoming CSV format?
- Which group-based searches do you actually use, and is any membership source recoverable?
- Confirmed geocoding goal: manually use the existing control panel to fill missing person coordinates after CSV import. Next establish current observed behaviour.
- Confirmed: preserve one representative match per distinct combination of trees, select the valid match closest to the present time, and replace the user's existing duplicate list when importing a complete validated report. Results will be CSV; the user will manually create the first sample with one group. Then verify access and run a small read-only matching pilot. Export destination, all-own-import scope and new dated copies are already confirmed.
- Which historical collection should be the first accessible example?
- For segments, should edits live in the database, a Sheet, or another Drive file? What sample format and genome build are in use?

## Working rhythm

Keep one active task and one next task. Start each session with a concrete action of at most ten minutes, such as tracing the upload URL. Stop when the stated finish is met, record the evidence and choose the next small task. Avoid making the painter or Google integration a prerequisite for proving imports.

## Planning-session status

- Completed: initial CSV import, TreeRecord, Origin and group-usage inspection; draft roadmap saved.
- User confirmed: TreeRecord appears populated for new CSV imports; additional creation code is not currently required.
- User confirmed: the final location action updates latitude/longitude; cache-query results show Fen Stanton variants with coordinates.
- Completed at the user's request: renamed the action to "Apply cached coordinates to people" and aligned the completion message; JSX parsing and diff checks passed.
- Completed at the user's request: unknown/blank place searches return no match; 19 selected place-related tests passed.
- Completed at the user's request: coordinate selection, SQL writes and completion status use the authenticated user's selected import; 26 selected unit/regression tests and one disposable SQL integration test passed.
- Completed at the user's request: supplied coordinates skip cache admission and enrichment; missing pairs alone are filled. 66 selected unit/regression tests and one disposable SQL integration test passed.
- Completed: the MayflowerMewsings Export to Drive button creates dated snapshots of all imports owned by the website user. Local Google configuration, ownership mapping, separate genealogy-account consent, first real upload and complete ChatGPT readback are verified; see `docs/DriveExportSetup.md`. Next produce a small candidate duplicate report.
- Unresolved-place reporting remains on the backlog.
- User confirmed: unresolved places may remain without coordinates and be listed for later review; original source text is retained.
- Application changes comprise the authorized UI wording, lookup/scoping/preservation fixes and Drive-export feature with tests. The assistant created and dropped isolated LocalDB test databases and configured/restarted the local API. The user performed the manual website and SQL checks, authorized the separate Drive account and initiated the real export. ChatGPT read the exported files and verified their contents; this verification made no genealogy database updates or migrations.
