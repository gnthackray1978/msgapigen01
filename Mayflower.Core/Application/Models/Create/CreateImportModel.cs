using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace FTMContextNet.Application.Models.Create
{
    public class CreateImportModel
    {
        public string FileName { get; set; } = string.Empty;

        public string FileSize { get; set; } = string.Empty;

        public bool Selected { get; set; }
        
    }
}
