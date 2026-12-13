# Instructions for agents

## Configuration

- Don't set default values of option classes (`*Options`) in code. Put the defaults in `appsettings.json` of the
  Host project, in the options' section, and keep the class properties without initializers (an empty string for a
  string is fine). Secrets such as API keys stay empty there and come from the environment or secrets.
