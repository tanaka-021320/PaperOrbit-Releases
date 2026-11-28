using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

var prior = File.ReadAllBytes(args[0]);
using var parts = ZipFile.OpenRead(args[1]);
var cache = Path.GetFullPath(args[2]);
var output = Path.GetFullPath(args[3]);
Directory.CreateDirectory(cache);
Directory.CreateDirectory(output);
using var manifest = JsonDocument.Parse(Read(parts, "index.json"));
var doc = manifest.RootElement;
Check(prior, doc.GetProperty("prior_sha256").GetString()!);
var packages = new Dictionary<string, ZipArchive>();
var rawSources = doc.GetProperty("sources");
var client = new HttpClient();
foreach (var name in new[] {"PaperOrbit.exe","PaperOrbit.Host.exe","PaperOrbitHost-v0.6.3.zip"})
{
    var file = doc.GetProperty("files").GetProperty(name);
    var destination = Path.Combine(output,name);
    using (var result = File.Create(destination))
    {
        foreach (var piece in file.GetProperty("pieces").EnumerateArray())
        {
            switch(piece[0].GetString())
            {
                case "prior":
                    result.Write(prior, piece[1].GetInt32(), piece[2].GetInt32()); break;
                case "literal":
                    var literal = Read(parts, "literal/"+piece[1].GetString());
                    Check(literal,piece[1].GetString()!); result.Write(literal); break;
                case "entry":
                    string hash = piece[1].GetString()!;
                    var source = rawSources.GetProperty(hash);
                    byte[] raw;
                    if (source[0].GetString()=="old")
                    {
                        using var subset = new MemoryStream(prior, source[1].GetInt32(), source[2].GetInt32());
                        if (source[3].GetBoolean()) { using var inflate = new DeflateStream(subset, CompressionMode.Decompress); raw = Bytes(inflate); }
                        else raw = Bytes(subset);
                    }
                    else
                    {
                        string package = source[1].GetString()!;
                        if (!packages.TryGetValue(package,out var zip))
                        {
                            var match = Regex.Match(package, @"^([a-z0-9.-]+?)\.(\d+\.\d+\.\d+(?:\.\d+)?)\.nupkg$");
                            if (!match.Success) throw new InvalidDataException(package);
                            string path = Path.Combine(cache,package);
                            if (!File.Exists(path))
                            {
                                var url = $"https://api.nuget.org/v3-flatcontainer/{match.Groups[1].Value}/{match.Groups[2].Value}/{package}";
                                using var response = await client.GetStreamAsync(url);
                                using var saved = File.Create(path); await response.CopyToAsync(saved);
                            }
                            zip = packages[package] = ZipFile.OpenRead(path);
                        }
                        raw = Read(zip, source[2].GetString()!);
                    }
                    Check(raw,hash);
                    var bytes = piece[2].GetBoolean() ? Encode(raw,piece[3].GetString()!,CompressionLevel.SmallestSize) : raw;
                    Check(bytes,piece[3].GetString()!); result.Write(bytes); break;
                case "hostzip":
                    var host = File.ReadAllBytes(Path.Combine(output,"PaperOrbit.Host.exe"));
                    result.Write(Encode(host,piece[1].GetString()!,CompressionLevel.Fastest)); break;
                default: throw new InvalidDataException("Invalid piece.");
            }
        }
    }
    Check(File.ReadAllBytes(destination),file.GetProperty("sha256").GetString()!);
    Console.WriteLine($"Verified {name} ({new FileInfo(destination).Length} bytes)");
}
foreach(var zip in packages.Values) zip.Dispose();
static byte[] Read(ZipArchive z, string key) { using var s=z.GetEntry(key)!.Open(); return Bytes(s); }
static byte[] Bytes(Stream s) { using var dest=new MemoryStream(); s.CopyTo(dest); return dest.ToArray(); }
static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static void Check(byte[] bytes,string hash) { if (Hash(bytes)!=hash) throw new InvalidDataException("Unexpected SHA-256, expected "+hash); }
static byte[] Encode(byte[] raw,string expected,CompressionLevel level) {
    foreach (var mode in new[]{level,CompressionLevel.Optimal,CompressionLevel.Fastest,CompressionLevel.SmallestSize}.Distinct()) {
        using var dest=new MemoryStream();
        using(var c=new DeflateStream(dest,mode,true)) c.Write(raw);
        var bytes=dest.ToArray(); if(Hash(bytes)==expected) return bytes;
    }
    throw new InvalidDataException("Compressed bytes do not match "+expected+" for input "+Hash(raw));
}