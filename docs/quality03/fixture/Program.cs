using System;
using System.IO;
var cmd=string.Join(" ",args);
File.AppendAllText(Environment.GetEnvironmentVariable("Q_LOG"),cmd+"\n");
if(cmd.StartsWith("info")) return 0;
if(cmd.StartsWith("compose down") && Environment.GetEnvironmentVariable("Q_MODE")=="down") {Console.Error.WriteLine("fixture down failure");return 3;}
if(cmd.StartsWith("compose up") && Environment.GetEnvironmentVariable("Q_MODE")=="conflict"){Console.Error.WriteLine("port is already allocated");return 9;}
return 0;
