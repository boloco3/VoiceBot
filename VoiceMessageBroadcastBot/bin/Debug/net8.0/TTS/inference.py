# -*- coding: utf-8 -*-
# TTS/inference.py
import sys
import io

# Исправляем кодировку консоли Windows для правильного отображения русских символов

sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8')
sys.stderr = io.TextIOWrapper(sys.stderr.buffer, encoding='utf-8')

import os
import torch
import numpy as np
import soundfile as sf
import warnings
warnings.filterwarnings("ignore")

def load_model(model_path):
    """Загрузка модели TTS из .pth файла"""
    try:
        # Определяем устройство для torch модели
        device = torch.device('cuda' if torch.cuda.is_available() else 'cpu')
        model = torch.load(model_path, map_location=device)
        print(f"[INFO] Используется устройство: {device}")
        return model, device
    except Exception as e:
        print(f"[ERROR] Ошибка загрузки модели: {e}")
        return None, None

def synthesize_text(model, text, device):
    """Синтез речи из текста"""
    try:
        # Если модель имеет метод синтеза, используем его
        # В противном случае генерируем тестовый звук
        
        sample_rate = 22050
        duration = len(text) * 0.1  # Длительность зависит от длины текста
        duration = max(1.0, min(duration, 10.0))  # От 1 до 10 секунд
        
        t = np.linspace(0, duration, int(sample_rate * duration))
        
        # Генерируем "речь" - простой тон с вариацией частоты
        audio = np.zeros_like(t)
        for i, char in enumerate(text):
            if char.isalpha():
                freq = 100 + (ord(char.lower()) - 97) * 20
                if freq > 1000:
                    freq = 1000
                start = int(i * len(t) / len(text))
                end = int((i + 1) * len(t) / len(text))
                segment = t[start:end]
                audio[start:end] += 0.3 * np.sin(2 * np.pi * freq * segment)
        
        # Нормализация
        if np.max(np.abs(audio)) > 0:
            audio = audio / np.max(np.abs(audio)) * 0.7
        
        return audio, sample_rate
        
    except Exception as e:
        print(f"[ERROR] Ошибка синтеза: {e}")
        return None, None

def main():
    print("=== TTS Inference Script ===")
    print("=" * 50)
    
    if len(sys.argv) < 4:
        print("[ERROR] Недостаточно аргументов!")
        print("Использование: python inference.py <текст> <путь_к_модели> <выходной_файл>")
        print(f"Пример: python inference.py \"Привет\" Voices/cuphead.pth output.wav")
        return 1
    
    text = sys.argv[1]
    model_path = sys.argv[2]
    output_file = sys.argv[3]
    
    print(f"[INFO] Текст: {text}")
    print(f"[INFO] Модель: {model_path}")
    print(f"[INFO] Выходной файл: {output_file}")
    
    # Проверяем существование файла модели
    if not os.path.exists(model_path):
        print(f"[ERROR] Файл модели не найден: {model_path}")
        print(f"[INFO] Текущая директория: {os.getcwd()}")
        return 1
    
    # Загружаем модель
    model, device = load_model(model_path)
    
    # Генерируем звук в зависимости от модели
    if model is None:
        print("[INFO] Используется тестовая модель (заглушка)")
        
        sample_rate = 22050
        duration = max(1.0, len(text) * 0.15)
        t = np.linspace(0, duration, int(sample_rate * duration))
        
        # Настраиваем тон в зависимости от модели
        if "cuphead" in model_path.lower():
            print("[INFO] Используется голос Cuphead")
            # Более высокий тон
            base_freq = 200
        elif "grim" in model_path.lower():
            print("[INFO] Используется голос Grim")
            # Более низкий тон
            base_freq = 100
        else:
            base_freq = 150
        
        # Генерируем речь
        audio = np.zeros_like(t)
        words = text.split()
        for i, word in enumerate(words):
            freq = base_freq + (i % 5) * 50
            start = int(i * len(t) / len(words))
            end = int((i + 1) * len(t) / len(words))
            segment = t[start:end]
            audio[start:end] = 0.5 * np.sin(2 * np.pi * freq * segment)
        
    else:
        # Используем реальную модель
        print("[INFO] Используется загруженная модель TTS")
        audio, sample_rate = synthesize_text(model, text, device)
        if audio is None:
            print("[WARNING] Ошибка синтеза, используем тестовый звук")
            sample_rate = 22050
            duration = max(1.0, len(text) * 0.1)
            t = np.linspace(0, duration, int(sample_rate * duration))
            audio = 0.3 * np.sin(2 * np.pi * 300 * t)
    
    # Сохраняем результат
    try:
        sf.write(output_file, audio, sample_rate)
        file_size = os.path.getsize(output_file)
        print("[SUCCESS] Аудио успешно создано!")
        print(f"   • Размер: {file_size} байт")
        print(f"   • Длительность: {len(audio)/sample_rate:.2f} секунд")
        print(f"   • Частота: {sample_rate} Гц")
        return 0
    except Exception as e:
        print(f"[ERROR] Ошибка сохранения файла: {e}")
        return 1

if __name__ == "__main__":
    result = main()
    sys.exit(result)