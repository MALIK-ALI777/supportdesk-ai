import sys
from pathlib import Path

# The service is a plain folder of modules, not an installed package.
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
