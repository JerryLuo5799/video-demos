# Azure Linux 4.0 ships OpenSSL 3.5, which .NET 10 needs for ML-KEM on Linux.
FROM mcr.microsoft.com/dotnet/runtime:10.0-azurelinux4.0@sha256:2570d9f98982418c50565301c446a9bf3258e9f8a87926f2bee816024215c25e
WORKDIR /app
COPY .work/publish/MlKemDemo/ .
ENTRYPOINT ["dotnet", "MlKemDemo.dll"]
