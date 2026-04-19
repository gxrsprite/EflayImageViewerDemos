using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;


public class AppGlobal
{
    public static IConfigurationRoot Config { get; set; }
    public static IServiceProvider Ioc { get; set; }
    public static IFreeSql Orm { get; set; }
}
