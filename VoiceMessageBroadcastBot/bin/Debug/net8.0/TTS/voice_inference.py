import sys 
import numpy as np 
import soundfile as sf 
 
print("Voice TTS Test") 
 
text = sys.argv[1] if len(sys.argv)  else "test" 
model = sys.argv[2] if len(sys.argv)  else "cuphead" 
output = sys.argv[3] if len(sys.argv)  else "output.wav" 
 
print(f"Text: {text}") 
print(f"Model: {model}") 
 
sample_rate = 24000 
duration = 2.0 
t = np.linspace(0, duration, int(sample_rate * duration)) 
audio = 0.5 * np.sin(2 * 3.14159 * 440 * t) 
sf.write(output, audio, sample_rate) 
print(f"Created: {output}") 
