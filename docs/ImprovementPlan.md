# MSGAPI and MayflowerMewsings improvement plan

Working draft — 30 November 2026. Update this plan as requirements are answered, one question at a time. Application changes require a specific implementation request; the user has requested the coordinate-action wording, place-lookup fix and update-scoping changes below.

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
- `UpdatePersonLocations.Execute` still assigns cache coordinates without a missing-coordinate guard. Selection and SQL writes are now restricted to the authenticated user's selected import, but supplied coordinates within that import are not yet protected.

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

The user has confirmed that the final control-panel action updates latitude/longitude. Preservation of supplied coordinates and correct handling of unmatched places remain unverified; the source issues below should be addressed before broader update testing.

### Findings from the first manual test

1. **The clicked action only geocodes the place cache.** Website "GeoCode Location entries" calls `POST geocode/encode`, then `UpdatePlaceGeoData`, which writes `ukp.PlaceCache`. It does not call the person update handler. The local API log records a 30 November 2026 run ending "Update Finished" at 18:14:29 UTC; that message alone does not confirm successful results for each place.
2. **Applying to people is a separate, misleadingly named action.** "Update County and Country fields of FTMPerson table" calls `PUT data/persons/locations` and `UpdatePersonLocations`, which writes Lat/Lng to DNA.FTMPersonView.
3. **The screenshot's place names may be skipped before geocoding.** `PersonPlaceCache.Insert` only accepts places passing `PlaceNameFormatter.ValidateSupportedNation`: at least three slash-separated components and text containing England or Wales. A value such as `Fen Stanton/Huntingdonshire` fails this rule. This explains why a two-component place would not be added by "Adding missing locations"; its current cache presence still needs checking.
4. **The person update was broader than required — scoping now fixed.** It originally selected people across imports and wrote by Id alone. The handler now captures the authenticated user's selected import once, both person selection and SQL persistence filter by ImportId and UserId, and completion status uses that same scope. Preserving supplied values within the selected import remains the next task.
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

This completes the lookup fix. Update scoping was completed next, as described below. Listing unresolved places and preserving supplied coordinates remain separate work.

## Completed small task: scope coordinate updates to the selected import

At the user's request, restricted the apply-coordinates operation through the whole path:

- Resolve exactly one selected import belonging to the signed-in user. Missing or ambiguous own selections return an invalid-request result before lookup or writing; unauthenticated users are rejected.
- Capture user/import once so a selection change during processing cannot redirect the write or completion status.
- Filter person selection and the final parameterized SQL update by both ImportId and UserId.
- Use the database row Id for updates, rather than CSV/GED-local PersonId, which legacy records can reuse.
- Replace the shared `dbo.__TempLocationUpdate` staging table in this path with a connection-local temporary table. Concurrent operations cannot mix staging rows, and no database migration is needed. Other legacy import-selection methods are unchanged.

**Validation:** 26 selected unit/regression tests passed, including own-user selection, absent/ambiguous selection, changes in selection during processing, database ID selection and ownership of completion status. One SQL Server LocalDB integration test also passed: it deliberately supplied IDs from other imports/users, verified all coordinate fields were unchanged outside scope, and ran two differently scoped updates concurrently. The SQL test uses a new disposable database and no application credentials; the database was dropped after the test. LocalDB required execution outside the sandbox after its runtime could not start inside it. Build output was isolated from the running API. `git diff --check` passed.

Tests are in `Mayflower.Tests/UpdatePersonLocationsTests.cs` and `Mayflower.Tests/CoordinateUpdateSqlTests.cs`. Opt into the latter with `MSGAPI_TEST_COORDINATES_LOCALDB=1`. Restart/rebuild MSGAPI to load the changes into the running application. No genealogy database records were updated by the assistant.

## Next small task: preserve supplied coordinates

Restrict coordinate application to missing values within the already-scoped import. Define primary/alternate coordinate-pair handling and the missing-value indicator before implementation; zero alone can be a valid coordinate. Keep original source place text intact.

**Finish:** tests show that supplied primary/alternate coordinate pairs remain unchanged, missing pairs can be filled from a matching cached place, and an unresolved place receives no inferred coordinates. Implementation has not yet been requested. Unresolved-place reporting follows separately.

### Source place quality

The user notes that some malformed place text comes directly from the source CSV. Fixing every source address is not a prerequisite for progress.

Confirmed first-version policy:

- Preserve original place text and coordinates supplied by the CSV.
- Use a normalized value for lookup, keeping the source text intact.
- Fill missing coordinates only when the place can be matched reliably. A near alphabetical cache entry is not a valid match.
- Leave unresolved places without inferred coordinates and provide a list for later review. Manual correction tools and more advanced matching can follow if useful.

The user confirmed that leaving unresolvable places without coordinates and listing them for later review is acceptable. Resolving every malformed source address is outside the first-version finish criteria.

## Ordered backlog

| Order | Small deliverable | Clear finish / dependency |
| --- | --- | --- |
| 1 | New CSV imports populate TreeRecord — user checked. | Treat creation as working. Use the optional diagnostic only if a specific discrepancy emerges. |
| 2 | Reconcile CSV documentation with the implementation. | Documentation accurately describes trees, groups, Origin and person/parent ID remapping. Historical data repair is a separate task only if needed. |
| 3 | Coordinate-action wording, exact place matching and update scoping completed. | Syntax/diff checks and focused unit/SQL tests passed. Next preserve supplied coordinates, then provide unresolved-place reporting. |
| 4 | Decide and complete SubTreeName retirement. | Confirm whether removal means the DB/model field or also the CSV header; inventory both repositories, choose existing-data reconciliation, update all affected persistence paths and verify import/read behaviour. Requires separate approval to implement under the present planning-only scope. |
| 5 | Clarify tree-group behaviour. | Describe the current user-facing group search/filter purpose; decide whether file groups suffice or whether a new source for original memberships is needed. Do not invent lost memberships or equate SubGroup with them without evidence. |
| 6 | Make a small FTMPersonView snapshot readable by ChatGPT. | Choose account, fields, import scope and destination; export one selected import and demonstrate access from the intended ChatGPT connection. Start with a manual, one-way snapshot; decide refresh automation and scale after this works. |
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
- Which Google account is connected to ChatGPT, and what subset and refresh frequency are useful?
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
- Next small task: preserve coordinates supplied in the CSV within the selected import.
- User confirmed: unresolved places may remain without coordinates and be listed for later review; original source text is retained.
- Application changes comprise the authorized UI strings in MayflowerMewsings and the lookup/scoping fixes with tests in MSGAPI. The assistant created and dropped only an isolated LocalDB test database; no genealogy database updates, migrations or uploads were executed. The user performed the manual website and SQL checks described above.
