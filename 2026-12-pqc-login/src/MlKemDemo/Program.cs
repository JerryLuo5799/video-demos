using System.Runtime.InteropServices;
using System.Security.Cryptography;

Console.WriteLine($"Runtime: {RuntimeInformation.FrameworkDescription} on {RuntimeInformation.OSDescription}");
Console.WriteLine($"MLKem.IsSupported: {MLKem.IsSupported}");
if (!MLKem.IsSupported)
    return 1;

// 服务端：生成 ML-KEM-768 密钥对，只把公钥（封装密钥）发出去
using MLKem server = MLKem.GenerateKey(MLKemAlgorithm.MLKem768);
byte[] publicKey = server.ExportEncapsulationKey();

// 客户端：只拿到公钥，封装出一个共享密钥和一段密文
using MLKem client = MLKem.ImportEncapsulationKey(MLKemAlgorithm.MLKem768, publicKey);
client.Encapsulate(out byte[] ciphertext, out byte[] clientSecret);

// 服务端：用私钥解封装密文，得到同一个共享密钥
byte[] serverSecret = server.Decapsulate(ciphertext);

bool same = CryptographicOperations.FixedTimeEquals(clientSecret, serverSecret);
Console.WriteLine($"public key (encapsulation key): {publicKey.Length} bytes");
Console.WriteLine($"ciphertext:                     {ciphertext.Length} bytes");
Console.WriteLine($"shared secret:                  {clientSecret.Length} bytes");
Console.WriteLine($"both sides got the same secret: {same}");
return same ? 0 : 2;
