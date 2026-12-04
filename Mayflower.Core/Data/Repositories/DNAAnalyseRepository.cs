using ConfigHelper;
using FTMContextNet.Domain.Entities.Persistent.Cache;
using Microsoft.EntityFrameworkCore;
using MSGSharedData.Data.Services.Helpers;
using MSGSharedData.Data.Services.interfaces.services;
using MSGSharedData.Domain.Entities.NonPersistent;
using MSGSharedData.Domain.Entities.NonPersistent.DNAAnalyse;
using MSGSharedData.Domain.Entities.NonPersistent.RequestQueries;
using System.Diagnostics;

namespace MSGSharedData.Data.Services
{
    public class DNAAnalyseRepository: IDNAAnalyseListRepository
    {
        private readonly IMSGConfigHelper _imsConfigHelper;

        public DNAAnalyseRepository(IMSGConfigHelper imsConfigHelper)
        {
            _imsConfigHelper = imsConfigHelper;
        }

        public async Task<Results<FTMLatLng>> FTMLatLngList(DNASearchParamObj searchParams2)
        {

            var dupeList = new List<FTMLatLng>();

            var results = new Results<FTMLatLng>();

            int totalRecs = 0;

            results.Error = "";

            try
            {
                var a = new DNAContext(_imsConfigHelper.MSGGenDB01);

                //var treeDictionary = a.TreeRecord.ToDictionary(p => p.ID, p => p.Name);

                //treeDictionary.Add(0, "Unknown");

                GroupingsObj searchParams = searchParams2.ToGroupingsObj();

                searchParams.Mappings = a.TreeRecordMapGroup.ToList();

                dupeList = DNAContext.ListLatLongs(_imsConfigHelper.MSGGenDB01, searchParams);

            }
            catch (Exception e)
            {
                results.Error = e.Message;
            }

            results.LoginInfo = "";
            results.rows = dupeList;
            results.Page = 0;
            results.total_pages = totalRecs;
            results.total_rows = dupeList.Count();

            return results;
        }

        


        public async Task<Results<Dupe>> DupeList(DNASearchParamObj searchParams)
        {
            var dupeList = new List<Dupe>();

            var results = new Results<Dupe>();

            int totalRecs = 0;

            try
            {
                var a = new DNAContext(_imsConfigHelper.MSGGenDB01);
                List<string> validGroups = new List<string>();

                foreach (var group in a.DupeEntries.GroupBy(g => g.Ident))
                {
                    int validDateRange = group.Count();
                    int validName = group.Count();
                    int validLocation = group.Count();
                    int invalidPaternity = 0;
                    int invalidMaternity = 0;
                    // look through each of the people in this group.
                    // if any of them meet the search criteria.
                    // if all of the criteria are true we can say the group matches

                    foreach (var match in group)
                    {

                        if (match.Id == 582)
                        {
                            Debug.WriteLine("");
                        }

                        if (searchParams.YearEnd > 0 && searchParams.YearStart > 0)
                        {
                            if (match.YearStart == 0) match.YearStart = searchParams.YearStart;
                            if (match.YearEnd == 0) match.YearEnd = searchParams.YearEnd;

                            if ((searchParams.YearStart >= match.YearEnd ||
                                  match.YearStart >= searchParams.YearEnd))
                                validDateRange--;
                        }
                        
                        if (searchParams.Surname != "")
                        {
                            if (!match.Surname.Contains(searchParams.Surname))
                                validName--;
                        }

                        if (searchParams.Location != "" )
                        {
                            if (!match.Location.ToLower().Contains(searchParams.Location))
                                validLocation--;
                        }

                      
                        if (searchParams.IsMaternal)
                        {
                            if (match.Origin.ToLower().Contains("|pat"))
                                invalidMaternity ++;
                        }

                        if (searchParams.IsPaternal)
                        {
                            if (match.Origin.ToLower().Contains("|mat"))
                                invalidPaternity++;
                        }
                        
                    }

                    if ((validLocation > 0) && (validName>0) && (validDateRange>0) 
                        && (invalidPaternity == 0) && (invalidMaternity == 0))
                    {
                        validGroups.Add(group.Key);
                    }
                }
 

                var unpaged = a.DupeEntries
                    .Where(w=> validGroups.Contains(w.Ident))
                      .DupeSortIf(searchParams.SortColumn, searchParams.SortOrder);

                totalRecs = unpaged.Count();

                foreach (var app in unpaged.Skip(searchParams.Offset).Take(searchParams.Limit))
                {
                    dupeList.Add(new Dupe()
                    {
                        Id = app.Id,
                        FirstName = app.FirstName ?? "",
                        Surname = app.Surname ?? "",
                        YearStart = app.YearStart,
                        YearEnd = app.YearEnd,
                        Ident = app.Ident ?? "",
                        Location = app.Location ?? "",
                        Origin = app.Origin ?? "",
                        PersonId = app.PersonId

                    });
                }


            }
            catch (Exception e)
            {

                results.Error = e.Message;
            }



            results.rows = dupeList;
            results.Page = searchParams.Offset == 0 ? 0 : searchParams.Offset / searchParams.Limit;
            results.total_pages = totalRecs / searchParams.Limit;
            results.total_rows = totalRecs;

            return results;
        }

        public async Task<Results<FTMPersonLocation>> FTMLocSearch(DNASearchParamObj searchParams2)
        {

            var dupeList = new List<FTMPersonLocation>();

            var results = new Results<FTMPersonLocation>();

            Func<double?, double?, string> mergeDoublesToString = (m, a) =>
            {

                if (a.GetValueOrDefault() == 0 && m.GetValueOrDefault() != 0)
                    return m.GetValueOrDefault().ToString();
                return a.GetValueOrDefault().ToString();
            };

            Func<double?, double?, double> mergeDoubles = (m, a) =>
            {

                if (a.GetValueOrDefault() == 0 && m.GetValueOrDefault() != 0)
                    return m.GetValueOrDefault();

                return a.GetValueOrDefault();
            };

            Func<string, string, string> mergeLocations = (m, a) =>
            {

                if (!string.IsNullOrEmpty(m) && string.IsNullOrEmpty(a))
                    return m;
                return a ?? "";
            };

            Func<string, string> getLocation = (loc) => {
                string result = loc;
                var parts = loc.Split(',');
                if (parts.Length > 0)
                    result = parts[0];

                return result;
            };

            int totalRecs = 0;

            try
            {
                var a = new DNAContext(_imsConfigHelper.MSGGenDB01);


                var treeDictionary = a.TreeRecord.ToDictionary(p => p.Id.ToString(), p => p.Name);

                //    treeDictionary.Add("0", "Unknown");

                //todo fix hack
                GroupingsObj searchParams = searchParams2.ToGroupingsObj();
                searchParams.Mappings = a.TreeRecordMapGroup.ToList();

                var unpaged = a.FTMPersonView.Where(w => w.Surname != "")
                   .WhereIfOrigin(searchParams)
                   .WhereIfSurname(searchParams)
                   .WhereIfLocation(searchParams)
                   .WhereIfYearsBetween(searchParams).Select(s =>
                   new
                   {
                       s.AltLat,
                       s.AltLong,
                       BirthLat = s.Lat,
                       BirthLong = s.Lng,
                       //blongStr = mergeDoublesToString(s.BirthLong,s.AltLong),
                       blongStr = s.Lng.ToString(),
                       //  blatStr = mergeDoublesToString(s.BirthLat, s.AltLat),
                       blatStr = s.Lat.ToString(),
                       s.FirstName,
                       s.Id,
                       // locat = mergeLocations(s.Location,s.AltLocation),
                       locat = s.Location,
                       s.Origin,
                       s.PersonId,
                       s.Surname,
                       BirthFrom = s.YearStart,
                       BirthTo = s.YearEnd
                   }).ToList();

                totalRecs = unpaged.Count();
                int id = 0;

                foreach (var app in unpaged.GroupBy(x => new { x.blongStr, x.blatStr }))
                {
                    var personList = new List<FTMPersonSummary>();
                    decimal blat = 0;
                    decimal blong = 0;
                    string location = "xx";

                    foreach (var person in app)
                    {
                        personList.Add(new FTMPersonSummary()
                        {
                            FirstName = person.FirstName,
                            Surname = person.Surname,
                            TreeName = person.Origin,
                            Id = person.Id,
                            YearStart = person.BirthFrom,
                            YearEnd = person.BirthTo
                        });

                        //blat = mergeDoubles(person.BirthLat, person.AltLat);
                        blat = person.BirthLat;
                        //  blong = mergeDoubles(person.BirthLong, person.AltLong);
                        blong = person.BirthLong;

                        location = getLocation(person.locat);
                    }


                    dupeList.Add(new FTMPersonLocation()
                    {
                        BirthLat = blat,
                        BirthLong = blong,
                        LocationName = location.Replace("England", "").Replace('/', ' ').Trim(),
                        FTMPersonSummary = personList.OrderBy(o => o.TreeName).ToList(),
                        Id = id

                    }); ;

                    id++;
                }


            }
            catch (Exception e)
            {

                results.Error = e.Message;
            }



            results.rows = dupeList;
            results.Page = 0;
            results.total_pages = 1;
            results.total_rows = totalRecs;

            return results;
        }

        public async Task<Results<FTMView>> FTMViewList(DNASearchParamObj searchParams2)
        {

            var dupeList = new List<FTMView>();

            var results = new Results<FTMView>();

            // when opening tree selection this loads
            // and error with something like a null reference exception
            // i think a value is not supplied to the service


            //todo fix hack
            GroupingsObj searchParams = searchParams2.ToGroupingsObj();

            int totalRecs = 0;

            try
            {
                var a = new DNAContext(_imsConfigHelper.MSGGenDB01);

                //new GroupingsObj(searchParams, a.TreeRecordMapGroup.ToList()).Groupings = a.TreeRecordMapGroup.ToList();
                searchParams.SortColumn = "surname";

                var treeDictionary = a.TreeRecord.ToDictionary(p => p.Id.ToString(), p => p.Name);

                if (!treeDictionary.ContainsKey("0"))
                    treeDictionary.Add("0", "Unknown");

                searchParams.Mappings = a.TreeRecordMapGroup.ToList();

                var unpaged = a.FTMPersonView.Where(w => w.Surname != "")
                    .WhereIfOrigin(searchParams)
                    .WhereIfSurname(searchParams)
                    .WhereIfYearsBetween(searchParams)
                    .WhereIfLocationPrecise(searchParams.Location)
                      .FTMViewSortIf(searchParams.SortColumn, searchParams.SortOrder)
                      ;

                totalRecs = unpaged.Count();

                foreach (var app in unpaged.Skip(searchParams.Offset).Take(searchParams.Limit))
                {
                    dupeList.Add(new FTMView()
                    {
                        Id = app.Id,
                        FirstName = app.FirstName ?? "",
                        Surname = app.Surname ?? "",
                        AltLocation = app.AltLocation ?? "",
                        AltLat = app.AltLat,
                        AltLocationDesc = app.AltLocationDesc ?? "",
                        AltLong = app.AltLong,
                        YearStart = app.YearStart,
                        YearEnd = app.YearEnd,
                        BirthLat = app.Lat,
                        Location = app.Location ?? "",
                        BirthLong = app.Lng,
                        Origin = app.Origin,
                        PersonId = app.PersonId,
                        DirectAncestor = app.DirectAncestor

                    });
                }


            }
            catch (Exception e)
            {

                results.Error = e.Message;
            }



            results.rows = dupeList;
            results.Page = searchParams.Offset == 0 ? 0 : searchParams.Offset / searchParams.Limit;
            results.total_pages = totalRecs / searchParams.Limit;
            results.total_rows = totalRecs;

            return results;
        }

        public async Task<Results<FTMView>> FTMViewPlaces(DNASearchParamObj searchParams2)
        {
            var dupeList = new List<FTMView>();

            var results = new Results<FTMView>();
            //todo fix hack
            GroupingsObj searchParams = searchParams2.ToGroupingsObj();

            int totalRecs = 0;

            try
            {
                var a = new DNAContext(_imsConfigHelper.MSGGenDB01);

                var treeDictionary = a.TreeRecord.ToDictionary(p => p.Id.ToString(), p => p.Name);

                if (!treeDictionary.ContainsKey("0"))
                    treeDictionary.Add("0", "Unknown");



                searchParams.Mappings = a.TreeRecordMapGroup.ToList();

                var unpaged = a.FTMPersonView.WhereIfOrigin(searchParams)
                    .WhereIfYearsBetween(searchParams);

                totalRecs = unpaged.Count();

                foreach (var app in unpaged.Skip(searchParams.Offset).Take(searchParams.Limit))
                {
                    dupeList.Add(new FTMView()
                    {
                        Id = app.Id,
                        FirstName = app.FirstName ?? "",
                        Surname = app.Surname ?? "",
                        AltLocation = app.AltLocation ?? "",
                        AltLat = app.AltLat,
                        AltLocationDesc = app.AltLocationDesc ?? "",
                        AltLong = app.AltLong,
                        YearStart = app.YearStart,
                        YearEnd = app.YearEnd,
                        BirthLat = app.Lat,
                        Location = app.Location ?? "",
                        BirthLong = app.Lng,
                        Origin = treeDictionary[app.Origin],
                        PersonId = app.PersonId,
                        DirectAncestor = app.DirectAncestor

                    });
                }


            }
            catch (Exception e)
            {

                results.Error = e.Message;
            }



            results.rows = dupeList;
            results.Page = searchParams.Offset == 0 ? 0 : searchParams.Offset / searchParams.Limit;
            results.total_pages = totalRecs / searchParams.Limit;
            results.total_rows = totalRecs;

            return results;
        }

        public async Task<Results<PersonOfInterestSubset>> PersonOfInterestList(DNASearchParamObj searchParams)
        {
            var dupeList = new List<PersonOfInterestSubset>();
            var results = new Results<PersonOfInterestSubset>();

            int totalRecs = 0;

            try
            {
                var a = new DNAContext(_imsConfigHelper.MSGGenDB01);

                var unpaged = a.PersonsOfInterest
                    .WhereIfTesterName(searchParams)
                    .WhereIfSurnameBegins(searchParams)
                    .WhereIfLocation(searchParams)
                    .WhereIfMinCM(searchParams)
                    .WhereIfYearBetween(searchParams)
                      .PersonOfInterestSortIf(searchParams.SortColumn, searchParams.SortOrder);

                totalRecs = unpaged.Count();

                foreach (var app in unpaged.Skip(searchParams.Offset).Take(searchParams.Limit))
                {
                    dupeList.Add(new PersonOfInterestSubset()
                    {
                        Id = app.Id,
                        BirthCountry = app.BirthCountry ?? "",
                        BirthCounty = app.BirthCounty ?? "",
                        BirthPlace = app.Location ?? "",
                        BirthYear = app.Year,
                        ChristianName = app.ChristianName ?? "",
                        Confidence = app.Confidence,
                        CreatedDate = app.CreatedDate,
                        KitId = app.KitId,
                        Memory = app.Memory ?? "",
                        Name = app.Name ?? "",
                        RootsEntry = app.RootsEntry,
                        SharedCentimorgans = app.SharedCentimorgans,
                        TestAdminDisplayName = app.TestAdminDisplayName ?? "",
                        TestDisplayName = app.TestDisplayName ?? "",
                        TestGuid = app.TestGuid,
                        TreeUrl = app.TreeUrl ?? "",
                        Surname = app.Surname ?? "",

                        PersonId = app.PersonId


                    });
                }


            }
            catch (Exception e)
            {

                results.Error = e.Message;
            }



            results.rows = dupeList;
            results.Page = searchParams.Offset == 0 ? 0 : searchParams.Offset / searchParams.Limit;
            results.total_pages = totalRecs / searchParams.Limit;
            results.total_rows = totalRecs;

            return results;
        }

        public async Task<Results<TreeRec>> TreeList(DNASearchParamObj searchParams)
        {

            var results = new Results<TreeRec>();
            try
            {
                var a = new DNAContext(_imsConfigHelper.MSGGenDB01);

                // Use SQL-side filtering for efficiency
                var treeIdsQuery = a.TreeRecordMapGroup
                    .Where(w => EF.Functions.Like(w.GroupName, $"%{searchParams.TreeName}%"))
                    .Select(s => s.TreeId);

                IQueryable<TreeRecord> unpaged;

                if (!a.TreeRecordMapGroup.Any(w => EF.Functions.Like(w.GroupName, $"%{searchParams.TreeName}%")))
                {
                    unpaged = (IQueryable<TreeRecord>)a.TreeRecord.Where(tree => tree.IsActive)
                        .WhereIfName(searchParams.TreeName)
                        .TreeRecSortIf(searchParams.SortColumn, searchParams.SortOrder);
                }
                else
                {
                    unpaged = (IQueryable<TreeRecord>)a.TreeRecord.Where(tree => tree.IsActive)
                        .Where(s => treeIdsQuery.Contains(s.Id))
                        .TreeRecSortIf(searchParams.SortColumn, searchParams.SortOrder);
                }

                int totalRecs = await unpaged.CountAsync();

                var dupeList = await unpaged
                    .Skip(searchParams.Offset)
                    .Take(searchParams.Limit)
                    .Select(app => new TreeRec
                    {
                        Id = app.Id,
                        CM = app.CM,
                        Located = app.Located,
                        Origin = app.Origin ?? "",
                        PersonCount = app.PersonCount,
                        Name = app.Name
                    })
                    .ToListAsync();

                results.rows = dupeList;
                results.Page = searchParams.Limit == 0 ? 0 : searchParams.Offset / searchParams.Limit;
                results.total_pages = searchParams.Limit == 0 ? 0 : totalRecs / searchParams.Limit;
                results.total_rows = totalRecs;
            }
            catch (Exception e)
            {
                results.Error = e.Message;
            }

            return results;
        }

    }
}
