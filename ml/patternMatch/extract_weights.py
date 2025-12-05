# Extract weights from MLClassifierTriadDigit.cs for incremental learning
# Encoding: UTF-8

import re
import json
import os

def extract_weights_from_cs(cs_file_path):
    """Extract weights from C# file and return as numpy arrays"""
    if not os.path.exists(cs_file_path):
        return None
    
    with open(cs_file_path, 'r', encoding='utf-8') as f:
        content = f.read()
    
    weights = {}
    
    # Extract Layer0W (handles multi-line arrays)
    pattern = r'Layer0W\s*=\s*new\s*float\[\]\s*\{([^}]+)\};'
    match = re.search(pattern, content, re.DOTALL)
    if match:
        values_str = match.group(1)
        # Remove newlines and split by comma, then clean up
        values_str = re.sub(r'\s+', ' ', values_str)  # Replace all whitespace with single space
        values = []
        for v in values_str.split(','):
            v = v.strip().rstrip('f').strip()
            if v:
                try:
                    values.append(float(v))
                except ValueError:
                    pass
        if values:
            weights['Layer0W'] = values
    
    # Extract Layer0B
    pattern = r'Layer0B\s*=\s*new\s*float\[\]\s*\{([^}]+)\};'
    match = re.search(pattern, content, re.DOTALL)
    if match:
        values_str = match.group(1)
        values_str = re.sub(r'\s+', ' ', values_str)
        values = []
        for v in values_str.split(','):
            v = v.strip().rstrip('f').strip()
            if v:
                try:
                    values.append(float(v))
                except ValueError:
                    pass
        if values:
            weights['Layer0B'] = values
    
    # Extract Layer1W
    pattern = r'Layer1W\s*=\s*new\s*float\[\]\s*\{([^}]+)\};'
    match = re.search(pattern, content, re.DOTALL)
    if match:
        values_str = match.group(1)
        values_str = re.sub(r'\s+', ' ', values_str)
        values = []
        for v in values_str.split(','):
            v = v.strip().rstrip('f').strip()
            if v:
                try:
                    values.append(float(v))
                except ValueError:
                    pass
        if values:
            weights['Layer1W'] = values
    
    # Extract Layer1B
    pattern = r'Layer1B\s*=\s*new\s*float\[\]\s*\{([^}]+)\};'
    match = re.search(pattern, content, re.DOTALL)
    if match:
        values_str = match.group(1)
        values_str = re.sub(r'\s+', ' ', values_str)
        values = []
        for v in values_str.split(','):
            v = v.strip().rstrip('f').strip()
            if v:
                try:
                    values.append(float(v))
                except ValueError:
                    pass
        if values:
            weights['Layer1B'] = values
    
    if len(weights) == 4:
        return weights
    else:
        return None

def save_weights_json(weights, output_file):
    """Save weights to JSON file"""
    with open(output_file, 'w', encoding='utf-8') as f:
        json.dump(weights, f, indent=2)

if __name__ == '__main__':
    # Path to MLClassifierTriadDigit.cs
    script_dir = os.path.dirname(os.path.abspath(__file__))
    cs_file = os.path.join(script_dir, '..', '..', 'sources', 'vision', 'MLClassifierTriadDigit.cs')
    output_file = os.path.join(script_dir, 'data', 'current-weights.json')
    
    print("Extracting weights from MLClassifierTriadDigit.cs...")
    weights = extract_weights_from_cs(cs_file)
    
    if weights:
        # Create data directory if it doesn't exist
        os.makedirs(os.path.dirname(output_file), exist_ok=True)
        
        save_weights_json(weights, output_file)
        print("Weights extracted successfully!")
        print("Saved to: %s" % output_file)
        print("Layer0W: %d values" % len(weights['Layer0W']))
        print("Layer0B: %d values" % len(weights['Layer0B']))
        print("Layer1W: %d values" % len(weights['Layer1W']))
        print("Layer1B: %d values" % len(weights['Layer1B']))
    else:
        print("Failed to extract weights from MLClassifierTriadDigit.cs")
        print("This might be the first training, will start from scratch.")

