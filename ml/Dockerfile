# The ML module as a one-shot job: trains the event-link model on the recorded links of
# the database and the forecast model on its cases, and stores the suggestions and forecasts
# the application shows (fgml.run_all).
# Build context: the ml/ folder.

FROM python:3.12-slim
WORKDIR /app
COPY requirements.lock ./
RUN pip install --no-cache-dir -r requirements.lock \
 && useradd --uid 10001 --no-create-home fgml
# --chown: readable for the user below whatever the file modes on the host are.
COPY --chown=fgml fgml ./fgml
ENV PYTHONPATH=/app PYTHONDONTWRITEBYTECODE=1
USER fgml
ENTRYPOINT ["python", "-m", "fgml.run_all"]
