FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["src/Library.Shared/Library.Shared.csproj", "src/Library.Shared/"]
COPY ["src/Library.API/Library.API.csproj", "src/Library.API/"]
RUN dotnet restore "src/Library.API/Library.API.csproj"

COPY src/Library.Shared src/Library.Shared
COPY src/Library.API src/Library.API
RUN dotnet publish "src/Library.API/Library.API.csproj" \
    -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Library.API.dll"]
