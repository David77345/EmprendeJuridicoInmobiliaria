FROM mcr.microsoft.com/dotnet/sdk:10.0
WORKDIR /src
COPY Emprendemos.Api.csproj ./
RUN dotnet restore Emprendemos.Api.csproj
COPY tests/Emprendemos.Tests.csproj tests/
RUN dotnet restore tests/Emprendemos.Tests.csproj
COPY . ./
CMD ["dotnet","test","tests/Emprendemos.Tests.csproj","-c","Release","--no-restore","--logger","console;verbosity=normal"]
