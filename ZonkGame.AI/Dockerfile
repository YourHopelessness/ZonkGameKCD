FROM python:3.13-slim
WORKDIR /app
COPY requirements.txt .
RUN pip install --no-cache-dir -r requirements.txt
COPY grpc_services grpc_services
COPY scripts scripts
COPY simulator simulator
COPY trainer trainer
EXPOSE 50051
CMD ["python", "-m", "scripts.grpc_server_start", "--address", "0.0.0.0:50051"]
