"""IWE failure evidence; native headless shader messages are not mod initialization failures."""
def iwe_errors(text):
 return [line for line in text.splitlines() if
  ('[IWE]' in line and (' ERR ' in line or 'FAILED' in line or 'REJECTED' in line)) or
  ('[MODS]' in line and ('Failed initializing ModAPI instance' in line or 'Error while executing ModEvent' in line) and any(name in line for name in ('InfiniteWorldEngine','ZZ_InfiniteWorldTerrain')))]
