# One Linux image with the program and its UI. See "Run with Docker" in README.md.
# In a closed network, build it outside and move it with docker save and docker load.

FROM node:22-alpine AS ui
WORKDIR /src/recorder-ui
COPY src/recorder-ui/package*.json ./
RUN npm ci
COPY src/recorder-ui/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS host
WORKDIR /repo
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ src/
COPY --from=ui /src/Recorder.Host/wwwroot/ src/Recorder.Host/wwwroot/
RUN dotnet publish src/Recorder.Host -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=host /app ./
# The user "app" of the base image has no rights outside this folder.
RUN mkdir /data && chown app:app /data
USER app
ENV ASPNETCORE_URLS=http://+:5010 DataFolder=/data
VOLUME /data
EXPOSE 5010
ENTRYPOINT ["dotnet", "Recorder.Host.dll"]
