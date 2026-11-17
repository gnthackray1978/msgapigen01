using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Mayflower.Core.Domain.Entities.Persistent.Places
{
    public partial class Places
    {
        [Column("id")]
        public int Id { get; set; }
        [Column("placeid")]
        public int Placeid { get; set; }
        [Column("place15cd")]
        [StringLength(50)]
        public string Place15cd { get; set; } = string.Empty;
        [Column("placesort")]
        [StringLength(50)]
        public string Placesort { get; set; } = string.Empty;
        [Column("place15nm")]
        [StringLength(50)]
        public string Place15nm { get; set; } = string.Empty;
        [Column("splitind")]
        [StringLength(50)]
        public string Splitind { get; set; } = string.Empty;
        [Column("popcnt")]
        [StringLength(50)]
        public string Popcnt { get; set; } = string.Empty;
        [Column("descnm")]
        [StringLength(50)]
        public string Descnm { get; set; } = string.Empty;
        [Column("ctyhistnm")]
        [StringLength(50)]
        public string Ctyhistnm { get; set; } = string.Empty;
        [Column("ctyltnm")]
        [StringLength(50)]
        public string Ctyltnm { get; set; } = string.Empty;
        [Column("ctry15nm")]
        [StringLength(50)]
        public string Ctry15nm { get; set; } = string.Empty;
        [Column("cty15cd")]
        [StringLength(50)]
        public string Cty15cd { get; set; } = string.Empty;
        [Column("cty15nm")]
        [StringLength(50)]
        public string Cty15nm { get; set; } = string.Empty;
        [Column("lad15cd")]
        [StringLength(50)]
        public string Lad15cd { get; set; } = string.Empty;
        [Column("lad15nm")]
        [StringLength(50)]
        public string Lad15nm { get; set; } = string.Empty;
        [Column("laddescnm")]
        [StringLength(50)]
        public string Laddescnm { get; set; } = string.Empty;
        [Column("wd15cd")]
        [StringLength(50)]
        public string Wd15cd { get; set; } = string.Empty;
        [Column("par15cd")]
        [StringLength(50)]
        public string Par15cd { get; set; } = string.Empty;
        [Column("hlth12cd")]
        [StringLength(50)]
        public string Hlth12cd { get; set; } = string.Empty;
        [Column("hlth12nm")]
        [StringLength(50)]
        public string Hlth12nm { get; set; } = string.Empty;
        [Column("regd15cd")]
        [StringLength(50)]
        public string Regd15cd { get; set; } = string.Empty;
        [Column("regd15nm")]
        [StringLength(50)]
        public string Regd15nm { get; set; } = string.Empty;
        [Column("rgn15cd")]
        [StringLength(50)]
        public string Rgn15cd { get; set; } = string.Empty;
        [Column("rgn15nm")]
        [StringLength(50)]
        public string Rgn15nm { get; set; } = string.Empty;
        [Column("npark15cd")]
        [StringLength(50)]
        public string Npark15cd { get; set; } = string.Empty;
        [Column("npark15nm")]
        [StringLength(50)]
        public string Npark15nm { get; set; } = string.Empty;
        [Column("bua11cd")]
        [StringLength(50)]
        public string Bua11cd { get; set; } = string.Empty;
        [Column("pcon15cd")]
        [StringLength(50)]
        public string Pcon15cd { get; set; } = string.Empty;
        [Column("pcon15nm")]
        [StringLength(50)]
        public string Pcon15nm { get; set; } = string.Empty;
        [Column("eer15cd")]
        [StringLength(50)]
        public string Eer15cd { get; set; } = string.Empty;
        [Column("eer15nm")]
        [StringLength(50)]
        public string Eer15nm { get; set; } = string.Empty;
        [Column("pfa15cd")]
        [StringLength(50)]
        public string Pfa15cd { get; set; } = string.Empty;
        [Column("pfa15nm")]
        [StringLength(50)]
        public string Pfa15nm { get; set; } = string.Empty;
        [Column("gridgb1m")]
        [StringLength(50)]
        public string Gridgb1m { get; set; } = string.Empty;
        [Column("gridgb1e")]
        [StringLength(50)]
        public string Gridgb1e { get; set; } = string.Empty;
        [Column("gridgb1n")]
        [StringLength(50)]
        public string Gridgb1n { get; set; } = string.Empty;
        [Column("grid1km")]
        [StringLength(50)]
        public string Grid1km { get; set; } = string.Empty;
        [Column("lat")]
        [StringLength(50)]
        public string Lat { get; set; } = string.Empty;
        [Column("long")]
        [StringLength(50)]
        public string Long { get; set; } = string.Empty;
        [Column("FID")]
        [StringLength(50)]
        public string Fid { get; set; } = string.Empty;
    }
}
