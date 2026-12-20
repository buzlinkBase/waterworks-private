FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

# 1. Copy the Central Package Management files first for caching (ours, and the submodule's)
COPY ["Directory.Build.props", "Directory.Packages.props", "./"]
COPY ["tenantstore/Directory.Packages.props", "tenantstore/"]

# 2. Copy .csproj files - ensuring paths match the solution structure
COPY ["WaterWorks.Api/WaterWorks.Api.csproj", "WaterWorks.Api/"]
COPY ["WaterWorks.Core/WaterWorks.Core.csproj", "WaterWorks.Core/"]
COPY ["WaterWorks.Domain/WaterWorks.Domain.csproj", "WaterWorks.Domain/"]
COPY ["WaterWorks.Infrastructure/WaterWorks.Infrastructure.csproj", "WaterWorks.Infrastructure/"]

# 3. Copy submodule .csproj files
COPY ["tenantstore/Services/Shared/Onepunch.Common.Lib/Onepunch.Common.Lib.csproj", "tenantstore/Services/Shared/Onepunch.Common.Lib/"]
COPY ["tenantstore/Services/Shared/Onepunch.Common.Web/Onepunch.Common.Web.csproj", "tenantstore/Services/Shared/Onepunch.Common.Web/"]
COPY ["tenantstore/Services/Shared/Onepunch.AuditEngine/Onepunch.AuditEngine.csproj", "tenantstore/Services/Shared/Onepunch.AuditEngine/"]
COPY ["tenantstore/Services/Shared/Onepunch.AuditEngine.AspNetCore/Onepunch.AuditEngine.AspNetCore.csproj", "tenantstore/Services/Shared/Onepunch.AuditEngine.AspNetCore/"]
COPY ["tenantstore/Services/Shared/Onepunch.AuditEngine.EntityFrameworkCore/Onepunch.AuditEngine.EntityFrameworkCore.csproj", "tenantstore/Services/Shared/Onepunch.AuditEngine.EntityFrameworkCore/"]

# 4. Restore dependencies
RUN dotnet restore "WaterWorks.Api/WaterWorks.Api.csproj"

# 5. Copy the rest of the source code
COPY . .

# 6. Publish
FROM build AS publish
RUN dotnet publish "WaterWorks.Api/WaterWorks.Api.csproj" -c Release -o /app/publish /p:TreatWarningsAsErrors=false

FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS waterworks-service
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "WaterWorks.Api.dll"]
