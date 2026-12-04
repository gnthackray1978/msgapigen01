# Ancestry tree links

The Trees Overview page can match copied Ancestry search results to the subtrees in one of your imported files. Saved links open the UK Ancestry family view, focused on the person from the search result:

```text
https://www.ancestry.co.uk/family-tree/tree/212796605/family?cfpid=332814650819
```

## Use

1. Sign in to MayflowerMewsings and open Trees Overview.
2. Expand **Link trees to Ancestry** and choose the imported CSV containing those subtrees.
3. Paste the search-results table HTML, or load a `.txt` or `.html` file containing it.
4. Click **Preview links** and check the proposed subtree matches and links.
5. Click **Save matched links**. Saved rows show **Open in Ancestry** in the tree list.

Preview makes no changes. Save fills empty link fields only. Different existing links, duplicate mappings, ambiguous names and unmatched results are left for review. A preview expires after 15 minutes; changes to the imported trees require another preview.

The parser reads the main person link in each `tr.resultItem` row. It matches names exactly first (ignoring letter case and surrounding whitespace). If there is no exact match, it also tries removing the observed cM prefix and lineage suffixes, such as `_23_Anna!Fowler_mat` becoming `Anna!Fowler`. It does not use fuzzy name matching. Copy each additional results page separately; the importer does not fetch pages from Ancestry. Input is limited to 1 MiB and 5,000 person links per preview.

## Database and authentication

Run `Mayflower.Core/Data/Sql/20261204_AddTreeRecordAncestryLink.sql` against each target genealogy database before deploying the updated CSV importer. It adds the nullable `DNA.TreeRecord.AncestryLink` column and can be run again safely. The configured development database was checked on 4 December 2026 and already has the required column.

Restart MSGAPI after deploying, then refresh the website. The endpoints at `/trees/ancestry-links` use the website sign-in and the existing `DriveExport` website-client and user mapping configuration. A connected Google Drive is not required. Links are read and written through owner-scoped endpoints; the legacy public GraphQL tree query does not expose them.

Use **Update existing CSV** on the control panel to replace an existing import while keeping its tree IDs and links, even when the filename changes. Missing subtrees become inactive and retain their links for when they return. See [CSV updates](CsvUpdates.md).

When a separate new import is created instead, the importer also carries a saved link forward for the same filename/user and an identical subtree name if all nonempty previous links agree. That fallback depends on retaining the previous import; it does not replace people or prevent duplicate imports.
