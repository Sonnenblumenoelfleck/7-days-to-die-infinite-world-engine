"""What a finished native server log says about its end."""
def closed_cleanly(path):
 """True if IWE reported that the world was saved and closed. Reads the end of the log only."""
 try:
  if path.is_symlink():return False
  with path.open('rb') as f:
   f.seek(0,2);f.seek(max(0,f.tell()-4194304));text=f.read().decode('utf-8','replace')
 except OSError:return False
 return 'SHUTDOWN_COMPLETE sessionClosed=True' in text and 'SHUTDOWN_SAVE_FAILED' not in text
