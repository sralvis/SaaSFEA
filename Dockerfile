FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/SaaSFEA.Web/SaaSFEA.Web.csproj -c Release -o /app/publish

FROM nginx:1.31.9-alpine
COPY nginx.conf /etc/nginx/nginx.conf
COPY --from=build /app/publish/wwwroot /usr/share/nginx/html
EXPOSE 80
